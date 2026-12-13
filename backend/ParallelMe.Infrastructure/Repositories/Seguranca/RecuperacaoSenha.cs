using ParallelMe.Infrastructure.Repositories.Notificacoes;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;

namespace ParallelMe.Infrastructure.Repositories.Seguranca;

public sealed class RecuperacaoSenha(
    ParallelMeDbContext db, ConfiguracoesSeguranca configuracoes, ConfirmacaoEmail protecao,
    IHistoricoSenhaService historico, IAutenticacaoRepository autenticacao) : IRecuperacaoSenha
{
    internal const string TipoMensagem = "RECUPERACAO_SENHA";
    private sealed class TokenPendente
    {
        public long TokenRecuperacaoSenhaId { get; init; }
        public Guid UsuarioId { get; init; }
    }

    public async Task SolicitarAsync(string email, string enderecoIp, CancellationToken ct)
    {
        var regras = await configuracoes.ObterRecuperacaoAsync(ct);
        var chave = protecao.LerChave("RecuperacaoSenha:ChaveHmac");
        var cifra = protecao.LerChave("ConfirmacaoEmail:ChaveOutbox");
        var normalizado = email.Trim().ToUpperInvariant();
        var emailHash = HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes($"email:{normalizado}"));
        var ipHash = HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes($"ip:{enderecoIp}"));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await BloquearLimiteAsync($"recuperacao:email:{Convert.ToHexString(emailHash)}", ct);
        await BloquearLimiteAsync($"recuperacao:ip:{Convert.ToHexString(ipHash)}", ct);

        var agora = DateTime.UtcNow;
        var inicioIp = agora.AddMinutes(-regras.JanelaIP);
        var inicioConta = agora.AddMinutes(-regras.JanelaConta);
        var qtdIp = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM seguranca.SolicitacoesRecuperacaoSenha
            WHERE EnderecoIpHmac = {ipHash} AND DataSolicitacao >= {inicioIp}
            """).SingleAsync(ct);
        var qtdConta = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM seguranca.SolicitacoesRecuperacaoSenha
            WHERE EmailNormalizadoHmac = {emailHash} AND DataSolicitacao >= {inicioConta}
            """).SingleAsync(ct);
        if (qtdIp >= regras.MaxIP || qtdConta >= regras.MaxConta)
            return;

        var usuario = await db.Usuarios.FromSqlInterpolated($"""
            SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE EmailNormalizado = {normalizado}
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        var elegivel = usuario is { StatusConta: StatusContaEnum.Ativa, EmailConfirmado: true } &&
            await db.Credenciais.AsNoTracking().AnyAsync(c => c.UsuarioId == usuario.UsuarioId, ct);
        var solicitacao = Guid.NewGuid();
        var usuarioId = elegivel ? usuario!.UsuarioId : (Guid?)null;
        var resultado = elegivel ? "ACEITA" : "RECEBIDA";

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT seguranca.SolicitacoesRecuperacaoSenha
                (SolicitacaoId, UsuarioId, EmailNormalizadoHmac, EnderecoIpHmac, Resultado, DataSolicitacao)
            VALUES ({solicitacao}, {usuarioId}, {emailHash}, {ipHash}, {resultado}, {agora});
            """, ct);

        if (elegivel)
        {
            var token = RandomNumberGenerator.GetBytes(32);
            var hashToken = SHA256.HashData(token);
            var expira = agora.AddMinutes(regras.ValidadeMinutos);
            var envio = Guid.NewGuid();
            var destino = ConfirmacaoEmail.Cifrar(cifra, envio, "destino", usuario!.Email);
            var assunto = ConfirmacaoEmail.Cifrar(cifra, envio, "assunto", "Recuperação de senha do ParallelMe");
            var corpo = ConfirmacaoEmail.Cifrar(cifra, envio, "corpo",
                $"Token de recuperação: {Convert.ToHexString(token)}\n" +
                $"Validade: {regras.ValidadeMinutos} minutos. Se você não solicitou a recuperação, ignore esta mensagem.");

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.TokensRecuperacaoSenha
                SET DataRevogacao = {agora}, MotivoRevogacao = 'NOVO_TOKEN'
                WHERE UsuarioId = {usuarioId} AND DataUtilizacao IS NULL AND DataRevogacao IS NULL;

                INSERT seguranca.TokensRecuperacaoSenha
                    (UsuarioId, SolicitacaoId, HashToken, DataCriacao, DataExpiracao)
                VALUES ({usuarioId}, {solicitacao}, {hashToken}, {agora}, {expira});

                INSERT notificacoes.EmailOutbox
                    (EmailOutboxId, UsuarioId, SolicitacaoId, TipoMensagem, ChaveIdempotencia,
                     DestinoCifrado, AssuntoCifrado, CorpoCifrado, VersaoChaveCifragem)
                VALUES ({envio}, {usuarioId}, {solicitacao}, {TipoMensagem}, {envio.ToString("N")},
                    {destino}, {assunto}, {corpo}, {ConfirmacaoEmail.VersaoChave});
                """, ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task<bool> RedefinirAsync(string token, string novaSenha, CancellationToken ct)
    {
        if (token.Length != 64 || !token.All(Uri.IsHexDigit))
            return false;

        var regras = await configuracoes.ObterRecuperacaoAsync(ct);
        var hash = SHA256.HashData(Convert.FromHexString(token));
        var agora = DateTime.UtcNow;
        var pendente = await db.Database.SqlQuery<TokenPendente>($"""
            SELECT TokenRecuperacaoSenhaId, UsuarioId FROM seguranca.TokensRecuperacaoSenha
            WHERE HashToken = {hash} AND DataUtilizacao IS NULL AND DataRevogacao IS NULL
                AND DataExpiracao > {agora} AND QuantidadeTentativas < {regras.MaxTentativas}
            """).SingleOrDefaultAsync(ct);
        if (pendente is null)
            return false;

        AlteracaoSenhaPreparada preparada;
        try
        {
            preparada = await historico.PrepararAsync(pendente.UsuarioId, novaSenha, ct);
        }
        catch (DadosInvalidosException)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE seguranca.TokensRecuperacaoSenha SET QuantidadeTentativas = QuantidadeTentativas + 1
                WHERE TokenRecuperacaoSenhaId = {pendente.TokenRecuperacaoSenhaId}
                  AND DataUtilizacao IS NULL AND DataRevogacao IS NULL AND DataExpiracao > SYSUTCDATETIME()
                  AND QuantidadeTentativas < {regras.MaxTentativas};
                """, ct);
            throw;
        }

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var usuario = await db.Usuarios.FromSqlInterpolated($"""
            SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {pendente.UsuarioId}
            """).AsNoTracking().SingleOrDefaultAsync(ct);
        if (usuario is not { StatusConta: StatusContaEnum.Ativa, EmailConfirmado: true })
            return false;

        var alterados = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE seguranca.TokensRecuperacaoSenha SET DataUtilizacao = SYSUTCDATETIME()
            WHERE TokenRecuperacaoSenhaId = {pendente.TokenRecuperacaoSenhaId}
              AND DataUtilizacao IS NULL AND DataRevogacao IS NULL AND DataExpiracao > SYSUTCDATETIME()
              AND QuantidadeTentativas < {regras.MaxTentativas};
            """, ct);
        if (alterados != 1)
            return false;

        await historico.AplicarAsync(preparada, ct);
        await autenticacao.EncerrarTodasSessoesAsync(usuario.UsuarioId, "RECUPERACAO_SENHA", ct);
        await NotificacaoInterna.CriarAsync(db, usuario.UsuarioId, "RECUPERACAO_CONTA", "Senha recuperada",
            "A senha da sua conta foi redefinida e as sessões anteriores foram encerradas.",
            $"recuperacao:{pendente.TokenRecuperacaoSenhaId}", ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task BloquearLimiteAsync(string recurso, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @resultado int;
            EXEC @resultado = sys.sp_getapplock @Resource = {recurso}, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 5000;
            IF @resultado < 0 THROW 51000, 'Controle de frequência indisponível.', 1;
            """, ct);
    }
}
