using System.Buffers.Binary;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Notificacoes;
using ParallelMe.Infrastructure.Repositories.Usuarios;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

public sealed record EstadoTotp(bool Ativo, DateTime? ConfirmadoEm);
public sealed record CadastroTotp(Guid Id, DateTime ExpiraEm);
public sealed record ChaveCadastroTotp(Guid Id, DateTime ExpiraEm, string Segredo, string Uri);
public sealed record CodigosTotp(IReadOnlyList<string> Codigos);
public sealed record EventoTotp(string Tipo, DateTime DataEvento);
public enum MudancaTotp { Iniciar, Confirmar, Cancelar, Desativar, Regenerar }
public enum StatusTotp { Sucesso, CredenciaisInvalidas, Conflito }
public sealed record ResultadoTotp(StatusTotp Status, object? Dados = null);

public sealed class TotpConta(ParallelMeDbContext db, IConfiguration configuracao, IPasswordHasher hasher,
    IAutenticacaoRepository autenticacao, TimeProvider relogio)
{
    private sealed record Metodo(Guid MetodoAutenticacaoId, byte[]? SegredoProtegido, bool Ativo,
        DateTime DataCadastro, DateTime? DataConfirmacao, long? UltimoPassoTotp, Guid? SessaoCadastroId);

    public async Task<EstadoTotp> EstadoAsync(Guid usuario, CancellationToken ct)
    {
        var ativo = await AtivoAsync(db, usuario, ct);
        return new(ativo is not null, ativo?.DataConfirmacao);
    }

    public async Task<CadastroTotp?> PendenteAsync(Guid usuario, Guid sessao, CancellationToken ct)
    {
        var pendente = await PendenteAsync(db, usuario, sessao, ct);
        return pendente is null ? null : new(pendente.MetodoAutenticacaoId, pendente.DataCadastro.AddMinutes(10));
    }

    public Task<int> ContarCodigosAsync(Guid usuario, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM seguranca.CodigosRecuperacao
            WHERE UsuarioId = {usuario} AND DataUtilizacao IS NULL AND DataRevogacao IS NULL
            """).SingleAsync(ct);

    public Task<List<EventoTotp>> EventosAsync(Guid usuario, int pagina, CancellationToken ct)
        => db.Database.SqlQuery<EventoTotp>($"""
            SELECT TipoEvento AS Tipo, DataEvento FROM seguranca.EventosSeguranca
            WHERE UsuarioId = {usuario} AND TipoEvento IN ('TOTP_ATIVADO','TOTP_DESATIVADO','TOTP_CODIGOS_REGERADOS')
            """).OrderByDescending(e => e.DataEvento).ThenBy(e => e.Tipo).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public async Task<ResultadoTotp> AlterarAsync(Guid usuario, Guid sessao, string senha, MudancaTotp mudanca,
        Guid? cadastro, string? codigo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await ReautenticacaoConta.VerificarAsync(db, hasher, usuario, sessao, senha, ct) is null)
            return new(StatusTotp.CredenciaisInvalidas);

        var ativo = await AtivoAsync(db, usuario, ct);
        if (mudanca == MudancaTotp.Iniciar)
        {
            if (ativo is not null)
                return new(StatusTotp.Conflito);
            var chave = LerChave(configuracao);
            var segredo = RandomNumberGenerator.GetBytes(20);
            var id = Guid.NewGuid();
            var protegido = ConfirmacaoEmail.Cifrar(chave, id, "totp", Convert.ToBase64String(segredo));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE seguranca.MetodosAutenticacao WHERE UsuarioId = {usuario} AND TipoMetodo = 'TOTP' AND Confirmado = 0;
                INSERT seguranca.MetodosAutenticacao
                    (MetodoAutenticacaoId, UsuarioId, TipoMetodo, SegredoProtegido, SessaoCadastroId)
                VALUES ({id}, {usuario}, 'TOTP', {protegido}, {sessao});
                """, ct);
            var pendente = await PendenteAsync(db, usuario, sessao, ct) ?? throw new InvalidOperationException("Cadastro TOTP indisponível.");
            var chaveBase32 = Base32(segredo);
            var uri = $"otpauth://totp/ParallelMe:{usuario:N}?secret={chaveBase32}&issuer=ParallelMe&algorithm=SHA1&digits=6&period=30";
            await tx.CommitAsync(ct);
            return new(StatusTotp.Sucesso, new ChaveCadastroTotp(id, pendente.DataCadastro.AddMinutes(10), chaveBase32, uri));
        }

        if (mudanca is MudancaTotp.Confirmar or MudancaTotp.Cancelar)
        {
            var pendente = await PendenteAsync(db, usuario, sessao, ct);
            if (ativo is not null || pendente is null || pendente.MetodoAutenticacaoId != cadastro)
                return new(StatusTotp.Conflito);
            if (mudanca == MudancaTotp.Cancelar)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE seguranca.MetodosAutenticacao WHERE MetodoAutenticacaoId = {cadastro}
                    """, ct);
                await tx.CommitAsync(ct);
                return new(StatusTotp.Sucesso);
            }

            var passo = VerificarPasso(pendente, codigo, configuracao, relogio);
            if (passo is null)
                return new(StatusTotp.CredenciaisInvalidas);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.MetodosAutenticacao SET Ativo = 1, Confirmado = 1, DataConfirmacao = SYSUTCDATETIME(),
                    UltimoPassoTotp = {passo}, SessaoCadastroId = NULL
                WHERE MetodoAutenticacaoId = {cadastro}
                """, ct);
            var codigos = await SubstituirCodigosAsync(usuario, ct);
            await autenticacao.EncerrarOutrasSessoesAsync(usuario, sessao, "TOTP_ATIVADO", ct);
            await RegistrarEventoAsync(usuario, sessao, "TOTP_ATIVADO", ct);
            await tx.CommitAsync(ct);
            return new(StatusTotp.Sucesso, codigos);
        }

        if (ativo is null || !await ConsumirAsync(db, configuracao, relogio, ativo, usuario, codigo, ct,
                aceitarRecuperacao: mudanca == MudancaTotp.Desativar))
            return new(StatusTotp.CredenciaisInvalidas);

        CodigosTotp? novos = null;
        if (mudanca == MudancaTotp.Desativar)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.MetodosAutenticacao SET Ativo = 0, SegredoProtegido = NULL,
                    DataDesativacao = SYSUTCDATETIME()
                WHERE MetodoAutenticacaoId = {ativo.MetodoAutenticacaoId}
                """, ct);
            await RevogarCodigosAsync(usuario, ct);
            await autenticacao.EncerrarOutrasSessoesAsync(usuario, sessao, "TOTP_DESATIVADO", ct);
        }
        else
            novos = await SubstituirCodigosAsync(usuario, ct);

        await RegistrarEventoAsync(usuario, sessao, mudanca == MudancaTotp.Desativar ? "TOTP_DESATIVADO" : "TOTP_CODIGOS_REGERADOS", ct);
        await tx.CommitAsync(ct);
        return new(StatusTotp.Sucesso, novos);
    }

    internal static async Task<ResultadoConfirmacaoLogin> ValidarLoginAsync(ParallelMeDbContext db,
        IConfiguration? configuracao, TimeProvider relogio, Guid usuario, string? codigo, CancellationToken ct)
    {
        // Chamado com o bloqueio do usuário e dentro da mesma transação que grava a sessão.
        var ativo = await AtivoAsync(db, usuario, ct);
        if (ativo is null)
            return ResultadoConfirmacaoLogin.Sucesso;
        if (string.IsNullOrWhiteSpace(codigo))
            return ResultadoConfirmacaoLogin.FatorObrigatorio;
        return await ConsumirAsync(db, configuracao, relogio, ativo, usuario, codigo, ct, aceitarRecuperacao: true)
            ? ResultadoConfirmacaoLogin.Sucesso : ResultadoConfirmacaoLogin.FatorInvalido;
    }

    private static async Task<bool> ConsumirAsync(ParallelMeDbContext db, IConfiguration? configuracao, TimeProvider relogio,
        Metodo ativo, Guid usuario, string? codigo, CancellationToken ct, bool aceitarRecuperacao)
    {
        if (codigo is { Length: 32 } && aceitarRecuperacao && codigo.All(char.IsAsciiHexDigit))
        {
            var hash = SHA256.HashData(Convert.FromHexString(codigo));
            return await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.CodigosRecuperacao SET DataUtilizacao = SYSUTCDATETIME()
                WHERE UsuarioId = {usuario} AND HashCodigo = {hash} AND DataUtilizacao IS NULL AND DataRevogacao IS NULL
                """, ct) == 1;
        }

        var passo = VerificarPasso(ativo, codigo, configuracao, relogio);
        if (passo is null)
            return false;
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE seguranca.MetodosAutenticacao SET UltimoPassoTotp = {passo}, DataUltimoUso = SYSUTCDATETIME()
            WHERE MetodoAutenticacaoId = {ativo.MetodoAutenticacaoId} AND Ativo = 1
                AND (UltimoPassoTotp IS NULL OR UltimoPassoTotp < {passo})
            """, ct) == 1;
    }

    private static long? VerificarPasso(Metodo metodo, string? codigo, IConfiguration? configuracao, TimeProvider relogio)
    {
        if (codigo is not { Length: 6 } || !codigo.All(char.IsAsciiDigit) || metodo.SegredoProtegido is null)
            return null;
        var chave = LerChave(configuracao);
        var segredo = Convert.FromBase64String(EntregaConfirmacaoEmail.Decifrar(chave,
            metodo.MetodoAutenticacaoId, "totp", metodo.SegredoProtegido));
        var atual = relogio.GetUtcNow().ToUnixTimeSeconds() / 30;
        Span<byte> contador = stackalloc byte[8];
        Span<byte> assinatura = stackalloc byte[20];
        for (var passo = atual - 1; passo <= atual + 1; passo++)
        {
            if (passo <= metodo.UltimoPassoTotp)
                continue;
            BinaryPrimitives.WriteInt64BigEndian(contador, passo);
            HMACSHA1.HashData(segredo, contador, assinatura);
            var valor = (BinaryPrimitives.ReadInt32BigEndian(assinatura[(assinatura[^1] & 15)..]) & int.MaxValue) % 1000000;
            var esperado = valor.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            if (CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(esperado), System.Text.Encoding.ASCII.GetBytes(codigo)))
                return passo;
        }
        return null;
    }

    private async Task<CodigosTotp> SubstituirCodigosAsync(Guid usuario, CancellationToken ct)
    {
        await RevogarCodigosAsync(usuario, ct);
        var codigos = new List<string>(10);
        for (var i = 0; i < 10; i++)
        {
            var aleatorio = RandomNumberGenerator.GetBytes(16);
            var hash = SHA256.HashData(aleatorio);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT seguranca.CodigosRecuperacao (UsuarioId, HashCodigo) VALUES ({usuario}, {hash})
                """, ct);
            codigos.Add(Convert.ToHexString(aleatorio));
        }
        return new(codigos);
    }

    private Task<int> RevogarCodigosAsync(Guid usuario, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE seguranca.CodigosRecuperacao SET DataRevogacao = SYSUTCDATETIME()
            WHERE UsuarioId = {usuario} AND DataRevogacao IS NULL AND DataUtilizacao IS NULL
            """, ct);

    private async Task RegistrarEventoAsync(Guid usuario, Guid sessao, string tipo, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT seguranca.EventosSeguranca (UsuarioId, SessaoId, TipoEvento) VALUES ({usuario}, {sessao}, {tipo})
            """, ct);
        await NotificacaoInterna.CriarAsync(db, usuario, "2FA_ALTERADO", "Segurança da conta alterada",
            "A configuração de autenticação em duas etapas foi alterada.", $"2fa:{Guid.NewGuid():N}", ct);
    }

    private static Task<Metodo?> AtivoAsync(ParallelMeDbContext db, Guid usuario, CancellationToken ct)
        => db.Database.SqlQuery<Metodo>($"""
            SELECT MetodoAutenticacaoId, SegredoProtegido, Ativo, DataCadastro, DataConfirmacao, UltimoPassoTotp, SessaoCadastroId
            FROM seguranca.MetodosAutenticacao WHERE UsuarioId = {usuario} AND TipoMetodo = 'TOTP' AND Ativo = 1
            """).SingleOrDefaultAsync(ct);

    private static Task<Metodo?> PendenteAsync(ParallelMeDbContext db, Guid usuario, Guid sessao, CancellationToken ct)
        => db.Database.SqlQuery<Metodo>($"""
            SELECT MetodoAutenticacaoId, SegredoProtegido, Ativo, DataCadastro, DataConfirmacao, UltimoPassoTotp, SessaoCadastroId
            FROM seguranca.MetodosAutenticacao WHERE UsuarioId = {usuario} AND TipoMetodo = 'TOTP'
                AND Confirmado = 0 AND SessaoCadastroId = {sessao} AND DataCadastro > DATEADD(minute, -10, SYSUTCDATETIME())
            """).SingleOrDefaultAsync(ct);

    private static byte[] LerChave(IConfiguration? configuracao)
    {
        var chave = new byte[32];
        if (!Convert.TryFromBase64String(configuracao?["Seguranca:Totp:Chave"] ?? "", chave, out var tamanho) || tamanho != chave.Length)
            throw new ParametroSistemaIndisponivelException("A configuração do autenticador está indisponível.");
        return chave;
    }

    private static string Base32(byte[] bytes)
    {
        const string alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var texto = new System.Text.StringBuilder(32);
        var bits = 0;
        var buffer = 0;
        foreach (var octeto in bytes)
        {
            buffer = (buffer << 8) | octeto;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                texto.Append(alfabeto[(buffer >> bits) & 31]);
            }
        }
        if (bits != 0)
            texto.Append(alfabeto[(buffer << (5 - bits)) & 31]);
        return texto.ToString();
    }
}
