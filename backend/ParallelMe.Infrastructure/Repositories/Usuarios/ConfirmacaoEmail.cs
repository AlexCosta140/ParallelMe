using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;

using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public sealed class ConfirmacaoEmail(
    ParallelMeDbContext db, IParametroSistemaService parametros, IConfiguration configuracao) : IConfirmacaoEmail
{
    private static string Validade => EmailValidade.Chave;
    private static string Tentativas => EmailTentativas.Chave;
    private static string Reenvio => EmailReenvio.Chave;
    internal const string TipoMensagem = "CONFIRMACAO_EMAIL_CADASTRO";
    internal const string TipoAlteracao = "CONFIRMACAO_ALTERACAO_EMAIL";
    internal const string VersaoChave = "confirmacao-email-v1";

    internal sealed class CodigoPendente
    {
        public Guid ConfirmacaoEmailId { get; init; }
        public string EmailDestino { get; init; } = "";
        public string CodigoHash { get; init; } = "";
        public DateTime DataExpiracao { get; init; }
        public DateTime DataUltimoEnvio { get; init; }
        public short Tentativas { get; init; }
    }

    public async Task SolicitarAsync(string email, CancellationToken ct)
    {
        var (validade, _, reenvio) = await ObterParametros(ct);
        var chaveHash = LerChave("ConfirmacaoEmail:ChaveHmac");
        var chaveCifra = LerChave("ConfirmacaoEmail:ChaveOutbox");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var usuario = await BloquearUsuario(email, ct);
        if (usuario is null)
            return;

        var agora = DateTime.UtcNow;
        var codigoAnterior = await UltimoCodigo(usuario, ct);
        if (codigoAnterior is not null && codigoAnterior.DataUltimoEnvio.AddSeconds(reenvio) > agora)
            return;

        await EnfileirarAsync(usuario.UsuarioId, usuario.Email, 1, agora, validade, chaveHash, chaveCifra, ct);
        await tx.CommitAsync(ct);
    }

    internal bool Configurada =>
        !string.IsNullOrWhiteSpace(configuracao["ConfirmacaoEmail:ChaveHmac"]) ||
        !string.IsNullOrWhiteSpace(configuracao["ConfirmacaoEmail:ChaveOutbox"]);

    internal async Task EnfileirarCadastroAsync(Usuario usuario, CancellationToken ct)
    {
        var (validade, _, _) = await ObterParametros(ct);
        await EnfileirarAsync(usuario.UsuarioId, usuario.Email, 1, DateTime.UtcNow, validade,
            LerChave("ConfirmacaoEmail:ChaveHmac"), LerChave("ConfirmacaoEmail:ChaveOutbox"), ct);
    }

    internal async Task EnfileirarAsync(Guid usuario, string email, byte finalidade, DateTime agora, int validade,
        byte[] chaveHash, byte[] chaveCifra, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var codigo = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var hash = Convert.ToBase64String(CalcularHash(chaveHash, id, codigo));
        var expira = agora.AddMinutes(validade);
        var destino = Cifrar(chaveCifra, id, "destino", email);
        var tipo = finalidade == 1 ? TipoMensagem : TipoAlteracao;
        var assunto = Cifrar(chaveCifra, id, "assunto", finalidade == 1
            ? "Confirme seu e-mail no ParallelMe" : "Confirme a alteração de e-mail no ParallelMe");
        var corpo = Cifrar(chaveCifra, id, "corpo", $"Seu código é {codigo}. Ele expira em {validade} minutos.");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.ConfirmacoesEmail SET Cancelada = 1
            WHERE UsuarioId = {usuario} AND Finalidade = {finalidade} AND DataUtilizacao IS NULL AND Cancelada = 0;

            INSERT INTO usuarios.ConfirmacoesEmail
                (ConfirmacaoEmailId, UsuarioId, EmailDestino, CodigoHash, Finalidade, DataCriacao, DataExpiracao, DataUltimoEnvio)
            VALUES ({id}, {usuario}, {email}, {hash}, {finalidade}, {agora}, {expira}, {agora});

            INSERT INTO notificacoes.EmailOutbox
                (EmailOutboxId, UsuarioId, TipoMensagem, ChaveIdempotencia, DestinoCifrado, AssuntoCifrado, CorpoCifrado, VersaoChaveCifragem)
            VALUES ({id}, {usuario}, {tipo}, {id.ToString("N")}, {destino}, {assunto}, {corpo}, {VersaoChave});
            """, ct);
    }

    public async Task<bool> ConfirmarAsync(string email, string codigo, CancellationToken ct)
    {
        var (_, limite, _) = await ObterParametros(ct);
        var chaveHash = LerChave("ConfirmacaoEmail:ChaveHmac");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var usuario = await BloquearUsuario(email, ct);
        if (usuario is null)
            return false;

        var pendente = await UltimoCodigo(usuario, ct);
        var agora = DateTime.UtcNow;
        if (pendente is null || pendente.DataExpiracao <= agora || pendente.Tentativas >= limite)
            return false;

        if (!CodigoValido(pendente, codigo, chaveHash))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE usuarios.ConfirmacoesEmail SET Tentativas = Tentativas + 1
                WHERE ConfirmacaoEmailId = {pendente.ConfirmacaoEmailId}
                """, ct);
            await tx.CommitAsync(ct);
            return false;
        }

        var atualizado = await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId &&
                u.StatusConta == StatusContaEnum.PendenteConfirmacao && !u.EmailConfirmado)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.StatusConta, StatusContaEnum.Ativa)
                .SetProperty(u => u.EmailConfirmado, true)
                .SetProperty(u => u.DataConfirmacaoEmail, agora)
                .SetProperty(u => u.DataAlteracao, agora), ct);
        if (atualizado != 1)
            return false;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE usuarios.ConfirmacoesEmail SET DataUtilizacao = {agora}
            WHERE ConfirmacaoEmailId = {pendente.ConfirmacaoEmailId}
            """, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private Task<Usuario?> BloquearUsuario(string email, CancellationToken ct)
    {
        var normalizado = email.Trim().ToUpperInvariant();
        return db.Usuarios.FromSqlInterpolated($"""
            SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK)
            WHERE EmailNormalizado = {normalizado}
            """).AsNoTracking()
            .SingleOrDefaultAsync(u => u.StatusConta == StatusContaEnum.PendenteConfirmacao && !u.EmailConfirmado, ct);
    }

    private Task<CodigoPendente?> UltimoCodigo(Usuario usuario, CancellationToken ct) =>
        db.Database.SqlQuery<CodigoPendente>($"""
            SELECT ConfirmacaoEmailId, EmailDestino, CodigoHash, DataExpiracao, DataUltimoEnvio, Tentativas
            FROM usuarios.ConfirmacoesEmail
            WHERE UsuarioId = {usuario.UsuarioId} AND EmailDestino = {usuario.Email}
              AND Finalidade = 1 AND DataUtilizacao IS NULL AND Cancelada = 0
            """).OrderByDescending(c => c.DataUltimoEnvio).ThenByDescending(c => c.ConfirmacaoEmailId)
            .FirstOrDefaultAsync(ct);

    internal async Task<(int Validade, int Tentativas, int Reenvio)> ObterParametros(CancellationToken ct)
    {
        var valores = await parametros.ObterObrigatoriosAsync([Validade, Tentativas, Reenvio], ct);
        var validade = valores.ObterInteiro(Validade);
        var tentativas = valores.ObterInteiro(Tentativas);
        var reenvio = valores.ObterInteiro(Reenvio);
        if (!EmailValidade.Aceita(validade) || !EmailTentativas.Aceita(tentativas) || !EmailReenvio.Aceita(reenvio))
            throw new ParametroSistemaIndisponivelException("Parâmetros de confirmação de e-mail inválidos.");
        return (validade, tentativas, reenvio);
    }

    internal byte[] LerChave(string nome)
    {
        var chave = new byte[32];
        if (!Convert.TryFromBase64String(configuracao[nome] ?? "", chave, out var tamanho) ||
            tamanho != chave.Length)
            throw new ParametroSistemaIndisponivelException("A confirmação de e-mail não está configurada.");
        return chave;
    }

    internal static bool CodigoValido(CodigoPendente pendente, string codigo, byte[] chaveHash)
    {
        var hash = CalcularHash(chaveHash, pendente.ConfirmacaoEmailId, codigo);
        var armazenado = new byte[32];
        return codigo.Length == 6 && codigo.All(char.IsAsciiDigit) &&
            Convert.TryFromBase64String(pendente.CodigoHash, armazenado, out var tamanho) &&
            tamanho == armazenado.Length && CryptographicOperations.FixedTimeEquals(armazenado, hash);
    }

    private static byte[] CalcularHash(byte[] chave, Guid id, string codigo) =>
        HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes($"{id:N}:{codigo}"));

    internal static byte[] Cifrar(byte[] chave, Guid id, string campo, string conteudo)
    {
        var texto = Encoding.UTF8.GetBytes(conteudo);
        var envelope = new byte[12 + 16 + texto.Length];
        var nonce = envelope.AsSpan(0, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(chave, 16);
        aes.Encrypt(nonce, texto, envelope.AsSpan(28), envelope.AsSpan(12, 16),
            Encoding.UTF8.GetBytes($"{id:N}:{campo}"));
        return envelope;
    }
}
