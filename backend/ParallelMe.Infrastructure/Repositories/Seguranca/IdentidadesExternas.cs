using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

public enum ProvedorExterno : byte { Google = 1, Apple = 2 }
public sealed record IdentidadeExterna(Guid Id, string Provedor, DateTime VinculadaEm, DateTime? UltimoUsoEm);
public sealed record EventoIdentidadeExterna(long Id, string Evento, string? Provedor, DateTime DataEvento);
public sealed record DesafioExterno(Guid Id, string Provedor, string Nonce, DateTimeOffset ExpiraEm);
public sealed record ProvaExterna(string Subject, string Nonce);
public enum EstadoVinculo { Sucesso, Ausente, Invalido, Conflito }
public interface IValidadorIdentidadeExterna
{
    bool Disponivel(ProvedorExterno provedor);
    Task<ProvaExterna?> ValidarAsync(ProvedorExterno provedor, string idToken, CancellationToken ct);
}

public sealed class IdentidadesExternas(ParallelMeDbContext db, IValidadorIdentidadeExterna validador,
    IPasswordHasher hasher, AutenticacaoRepository autenticacao, ITokenService tokens, IUsuarioRepository usuarios,
    ConfiguracoesSeguranca configuracoes)
{
    private sealed record Vinculo(Guid Id, Guid UsuarioId, string Subject, bool Ativo);

    internal static string Nome(ProvedorExterno provedor) => provedor == ProvedorExterno.Google ? "google" : "apple";
    public bool Disponivel(ProvedorExterno provedor) => validador.Disponivel(provedor);

    public Task<List<IdentidadeExterna>> ListarAsync(Guid usuario, CancellationToken ct)
        => Vinculos(usuario).OrderBy(i => i.Provedor).ThenBy(i => i.Id).ToListAsync(ct);

    public Task<IdentidadeExterna?> ObterAsync(Guid usuario, Guid id, CancellationToken ct)
        => Vinculos(usuario).SingleOrDefaultAsync(i => i.Id == id, ct);

    public Task<List<EventoIdentidadeExterna>> HistoricoAsync(Guid usuario, int pagina, CancellationToken ct)
        => db.Database.SqlQuery<EventoIdentidadeExterna>($"""
            SELECT EventoSegurancaId AS Id, TipoEvento AS Evento, Descricao AS Provedor, DataEvento
            FROM seguranca.EventosSeguranca WHERE UsuarioId = {usuario}
                AND TipoEvento IN ('IDENTIDADE_VINCULADA','IDENTIDADE_DESVINCULADA','LOGIN_EXTERNO')
            """).OrderByDescending(e => e.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public async Task<DesafioExterno> CriarDesafioAsync(ProvedorExterno provedor, Guid? usuario, Guid? sessao, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var data = DateTimeOffset.UtcNow.AddMinutes(5);
        var hash = Hash(nonce);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE TOP (100) seguranca.DesafiosIdentidadeExterna WHERE ExpiraEm <= SYSUTCDATETIME();
            INSERT seguranca.DesafiosIdentidadeExterna (DesafioId, Provedor, HashNonce, UsuarioId, SessaoId, ExpiraEm)
            VALUES ({id}, {(byte)provedor}, {hash}, {usuario}, {sessao}, {data});
            """, ct);
        return new(id, Nome(provedor), nonce, data);
    }

    public Task<int> CancelarDesafioAsync(Guid usuario, Guid sessao, Guid id, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE seguranca.DesafiosIdentidadeExterna WHERE DesafioId = {id} AND UsuarioId = {usuario} AND SessaoId = {sessao}
                AND UtilizadoEm IS NULL
            """, ct);

    public async Task<EstadoVinculo> CadastrarAsync(ProvedorExterno provedor, Guid desafio, string idToken,
        CadastrarUsuarioRequest dados, CadastroUsuarioService cadastro, CancellationToken ct)
    {
        var prova = await ObterProvaAsync(provedor, desafio, null, null, idToken, ct);
        if (prova is null)
            return EstadoVinculo.Invalido;

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            if (await PorSubject(provedor, prova.Subject, bloquear: true).AnyAsync(ct))
                return EstadoVinculo.Conflito;
            if (!await ConsumirAsync(provedor, desafio, null, null, prova.Nonce, ct))
                return EstadoVinculo.Invalido;

            var usuario = await cadastro.CriarContaAsync(dados, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT usuarios.IdentidadesExternas (UsuarioId, Provedor, IdentificadorExterno)
                VALUES ({usuario}, {(byte)provedor}, {prova.Subject})
                """, ct);
            await RegistrarEventoAsync(usuario, null, "IDENTIDADE_VINCULADA", provedor, ct);
            await tx.CommitAsync(ct);
            return EstadoVinculo.Sucesso;
        }
        catch (EmailJaCadastradoException)
        {
            return EstadoVinculo.Conflito;
        }
    }

    public async Task<EstadoVinculo> VincularAsync(Guid usuario, Guid sessao, ProvedorExterno provedor, Guid desafio,
        string idToken, string senha, CancellationToken ct)
    {
        var prova = await ObterProvaAsync(provedor, desafio, usuario, sessao, idToken, ct);
        if (prova is null)
            return EstadoVinculo.Invalido;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await ReautenticacaoConta.VerificarAsync(db, hasher, usuario, sessao, senha, ct) is null ||
            !await ConsumirAsync(provedor, desafio, usuario, sessao, prova.Nonce, ct))
            return EstadoVinculo.Invalido;

        try
        {
            var vinculo = await PorSubject(provedor, prova.Subject, bloquear: true).SingleOrDefaultAsync(ct);
            if (vinculo is not null && (vinculo.UsuarioId != usuario ||
                !string.Equals(vinculo.Subject, prova.Subject, StringComparison.Ordinal)))
                return EstadoVinculo.Conflito;
            if (vinculo is { Ativo: true })
            {
                await tx.CommitAsync(ct);
                return EstadoVinculo.Sucesso;
            }
            if (await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM usuarios.IdentidadesExternas
                WHERE UsuarioId = {usuario} AND Provedor = {(byte)provedor} AND Ativa = 1
                """).AnyAsync(ct))
                return EstadoVinculo.Conflito;

            if (vinculo is null)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT usuarios.IdentidadesExternas (UsuarioId, Provedor, IdentificadorExterno)
                    VALUES ({usuario}, {(byte)provedor}, {prova.Subject})
                    """, ct);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE usuarios.IdentidadesExternas SET Ativa = 1, DataVinculacao = SYSUTCDATETIME()
                    WHERE IdentidadeExternaId = {vinculo.Id}
                    """, ct);
            await RegistrarEventoAsync(usuario, sessao, "IDENTIDADE_VINCULADA", provedor, ct);
            await tx.CommitAsync(ct);
            return EstadoVinculo.Sucesso;
        }
        catch (SqlException ex) when (ex.Number is 1205 or 2601 or 2627)
        {
            return EstadoVinculo.Conflito;
        }
    }

    public async Task<EstadoVinculo> DesvincularAsync(Guid usuario, Guid sessao, Guid id, string senha, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await ReautenticacaoConta.VerificarAsync(db, hasher, usuario, sessao, senha, ct) is null)
            return EstadoVinculo.Invalido;
        var identidade = await ObterAsync(usuario, id, ct);
        if (identidade is null)
            return EstadoVinculo.Ausente;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE usuarios.IdentidadesExternas WHERE IdentidadeExternaId = {id} AND UsuarioId = {usuario};
            DELETE seguranca.DesafiosIdentidadeExterna WHERE UsuarioId = {usuario};
            """, ct);
        await autenticacao.EncerrarOutrasSessoesAsync(usuario, sessao, "IDENTIDADE_DESVINCULADA", ct);
        await RegistrarEventoAsync(usuario, sessao, "IDENTIDADE_DESVINCULADA",
            identidade.Provedor == "google" ? ProvedorExterno.Google : ProvedorExterno.Apple, ct);
        await tx.CommitAsync(ct);
        return EstadoVinculo.Sucesso;
    }

    public async Task<AutenticarUsuarioResponse> EntrarAsync(ProvedorExterno provedor, Guid desafio, string idToken,
        string? codigoTotp, string? ip, string? agente, CancellationToken ct)
    {
        static AutenticarUsuarioResponse Falha() => new(false, "AUTENTICACAO_INVALIDA",
            "Identidade externa indisponível para autenticação.", null, null, null, false);

        var prova = await ObterProvaAsync(provedor, desafio, null, null, idToken, ct);
        if (prova is null)
            return Falha();
        var vinculo = await PorSubject(provedor, prova.Subject, bloquear: false).SingleOrDefaultAsync(ct);
        if (vinculo is not { Ativo: true } || !string.Equals(vinculo.Subject, prova.Subject, StringComparison.Ordinal))
            return Falha();

        var conta = await db.Usuarios.AsNoTracking().Include(u => u.Credencial).SingleOrDefaultAsync(u => u.UsuarioId == vinculo.UsuarioId, ct);
        if (conta?.Credencial is not { } senha)
            return Falha();
        var original = CredencialAutenticacao.Obter(conta, senha);
        var politica = await configuracoes.ObterLoginAsync(ct);
        var sessao = Sessao.Criar(conta.UsuarioId, null, ip?.Length <= 45 ? ip : null,
            agente?.Length > 1000 ? agente[..1000] : agente, DateTime.UtcNow.AddDays(politica.DuracaoSessaoDias));
        var refresh = tokens.GerarRefreshToken();
        var atualizacao = TokenAtualizacao.Criar(sessao.SessaoId, refresh.Hash, sessao.DataExpiracao);
        var resultado = await autenticacao.ConfirmarLoginExternoAsync(original, sessao, atualizacao, codigoTotp, async cancelar =>
        {
            var atual = await PorSubject(provedor, prova.Subject, bloquear: false).SingleOrDefaultAsync(cancelar);
            if (atual != vinculo || !await ConsumirAsync(provedor, desafio, null, null, prova.Nonce, cancelar))
                return false;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE usuarios.IdentidadesExternas SET DataUltimoUso = SYSUTCDATETIME()
                WHERE IdentidadeExternaId = {vinculo.Id} AND UsuarioId = {conta.UsuarioId}
                """, cancelar);
            // A sessão ainda será inserida pela mesma transação.
            await RegistrarEventoAsync(conta.UsuarioId, null, "LOGIN_EXTERNO", provedor, cancelar);
            return true;
        }, ct);
        if (resultado == ResultadoConfirmacaoLogin.FatorObrigatorio)
            return Falha() with { Codigo = "SEGUNDO_FATOR_OBRIGATORIO", Mensagem = "Informe o segundo fator." };
        if (resultado == ResultadoConfirmacaoLogin.FatorInvalido)
            await usuarios.RegistrarFalhaLoginAsync(original, politica.MaxFalhas, politica.BloqueioMinutos, ct);
        if (resultado != ResultadoConfirmacaoLogin.Sucesso)
            return Falha();

        var acesso = tokens.GerarTokenAcesso(conta.UsuarioId, sessao.SessaoId, senha.ExigirTrocaSenha);
        return new(true, senha.ExigirTrocaSenha ? "TROCA_SENHA_OBRIGATORIA" : "AUTENTICADO",
            senha.ExigirTrocaSenha ? "É necessário alterar sua senha antes de continuar." : "Autenticação realizada com sucesso.",
            acesso.Token, refresh.Token, acesso.ExpiraEm, senha.ExigirTrocaSenha);
    }

    private async Task<ProvaExterna?> ObterProvaAsync(ProvedorExterno provedor, Guid desafio,
        Guid? usuario, Guid? sessao, string idToken, CancellationToken ct)
    {
        var hash = await db.Database.SqlQuery<byte[]>($"""
            SELECT HashNonce AS [Value] FROM seguranca.DesafiosIdentidadeExterna
            WHERE DesafioId = {desafio} AND Provedor = {(byte)provedor} AND UtilizadoEm IS NULL AND ExpiraEm > SYSUTCDATETIME()
                AND ((UsuarioId = {usuario} AND SessaoId = {sessao}) OR (UsuarioId IS NULL AND {usuario} IS NULL))
            """).SingleOrDefaultAsync(ct);
        if (hash is null)
            return null;
        var prova = await validador.ValidarAsync(provedor, idToken, ct);
        return prova is not null && CryptographicOperations.FixedTimeEquals(hash, Hash(prova.Nonce)) ? prova : null;
    }

    private async Task<bool> ConsumirAsync(ProvedorExterno provedor, Guid desafio,
        Guid? usuario, Guid? sessao, string nonce, CancellationToken ct)
        => await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE seguranca.DesafiosIdentidadeExterna SET UtilizadoEm = SYSUTCDATETIME()
            WHERE DesafioId = {desafio} AND Provedor = {(byte)provedor} AND HashNonce = {Hash(nonce)}
                AND UtilizadoEm IS NULL AND ExpiraEm > SYSUTCDATETIME()
                AND ((UsuarioId = {usuario} AND SessaoId = {sessao}) OR (UsuarioId IS NULL AND {usuario} IS NULL))
            """, ct) == 1;

    private IQueryable<Vinculo> PorSubject(ProvedorExterno provedor, string subject, bool bloquear)
        => bloquear
            ? db.Database.SqlQuery<Vinculo>($"""
                SELECT IdentidadeExternaId AS Id, UsuarioId, IdentificadorExterno AS Subject, Ativa AS Ativo
                FROM usuarios.IdentidadesExternas WITH (UPDLOCK,HOLDLOCK)
                WHERE Provedor = {(byte)provedor} AND IdentificadorExterno = {subject}
                """)
            : db.Database.SqlQuery<Vinculo>($"""
                SELECT IdentidadeExternaId AS Id, UsuarioId, IdentificadorExterno AS Subject, Ativa AS Ativo
                FROM usuarios.IdentidadesExternas WHERE Provedor = {(byte)provedor} AND IdentificadorExterno = {subject}
                """);

    private IQueryable<IdentidadeExterna> Vinculos(Guid usuario) => db.Database.SqlQuery<IdentidadeExterna>($"""
        SELECT IdentidadeExternaId AS Id, CASE Provedor WHEN 1 THEN 'google' ELSE 'apple' END AS Provedor,
            DataVinculacao AS VinculadaEm, DataUltimoUso AS UltimoUsoEm
        FROM usuarios.IdentidadesExternas WHERE UsuarioId = {usuario} AND Ativa = 1
        """);

    private Task<int> RegistrarEventoAsync(Guid usuario, Guid? sessao, string evento, ProvedorExterno provedor, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT seguranca.EventosSeguranca (UsuarioId, SessaoId, TipoEvento, Descricao)
            VALUES ({usuario}, {sessao}, {evento}, {Nome(provedor)})
            """, ct);

    private static byte[] Hash(string nonce) => SHA256.HashData(Encoding.UTF8.GetBytes(nonce));
}
