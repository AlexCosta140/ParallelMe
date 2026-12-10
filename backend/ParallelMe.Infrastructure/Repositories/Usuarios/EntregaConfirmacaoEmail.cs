using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Usuarios;

public sealed class EntregaConfirmacaoEmail(
    ParallelMeDbContext db, ConfirmacaoEmail confirmacao, IConfiguration configuracao)
{
    private sealed class Mensagem
    {
        public Guid EmailOutboxId { get; init; }
        public byte[] DestinoCifrado { get; init; } = [];
        public byte[] AssuntoCifrado { get; init; } = [];
        public byte[] CorpoCifrado { get; init; } = [];
        public short QuantidadeTentativas { get; init; }
        public DateTime DataExpiracao { get; init; }
        public bool Cancelada { get; init; }
        public DateTime? DataUtilizacao { get; init; }
    }

    public async Task<bool> ProcessarAsync(CancellationToken ct)
    {
        var chave = confirmacao.LerChave("ConfirmacaoEmail:ChaveOutbox");
        var host = configuracao["ConfirmacaoEmail:Smtp:Host"]!;
        var remetente = new MailAddress(configuracao["ConfirmacaoEmail:Smtp:Remetente"]!);
        var porta = int.TryParse(configuracao["ConfirmacaoEmail:Smtp:Porta"], out var configurada) ? configurada : 587;
        var tentativaId = Guid.NewGuid().ToString("N");
        var agora = DateTime.UtcNow;
        var tipo = ConfirmacaoEmail.TipoMensagem;
        var versao = ConfirmacaoEmail.VersaoChave;
        var disponiveis = db.Database.SqlQuery<Mensagem>($"""
            SELECT e.EmailOutboxId, e.DestinoCifrado, e.AssuntoCifrado, e.CorpoCifrado,
                   e.QuantidadeTentativas, COALESCE(c.DataExpiracao, t.DataExpiracao, v.DataExpiracao) AS DataExpiracao,
                   CONVERT(bit, CASE WHEN c.Cancelada = 1 OR t.DataRevogacao IS NOT NULL
                       OR (v.ConviteId IS NOT NULL AND (v.StatusConvite <> 1 OR vida.StatusVida <> 1)) THEN 1 ELSE 0 END) AS Cancelada,
                   COALESCE(c.DataUtilizacao, t.DataUtilizacao, v.DataResposta) AS DataUtilizacao
            FROM notificacoes.EmailOutbox e
            LEFT JOIN usuarios.ConfirmacoesEmail c ON c.ConfirmacaoEmailId = e.EmailOutboxId AND e.TipoMensagem IN ({tipo}, {ConfirmacaoEmail.TipoAlteracao})
            LEFT JOIN seguranca.TokensRecuperacaoSenha t ON t.SolicitacaoId = e.SolicitacaoId
                AND e.TipoMensagem = {RecuperacaoSenha.TipoMensagem}
            LEFT JOIN vidas.Convites v ON v.ConviteId = e.EmailOutboxId AND e.TipoMensagem = {ConviteVidaRepository.TipoMensagem}
            LEFT JOIN vidas.Vidas vida ON vida.VidaId = v.VidaId
            WHERE (c.ConfirmacaoEmailId IS NOT NULL OR t.TokenRecuperacaoSenhaId IS NOT NULL OR v.ConviteId IS NOT NULL)
              AND e.VersaoChaveCifragem = {versao}
              AND ((e.StatusProcessamento = 'PENDENTE' AND COALESCE(e.DataProximaTentativa, e.DataAgendada) <= {agora})
                OR (e.StatusProcessamento = 'PROCESSANDO' AND e.DataLimiteProcessamento <= {agora}))
            """);

        var mensagem = await disponiveis.OrderBy(e => e.DataExpiracao).FirstOrDefaultAsync(ct);
        if (mensagem is null)
            return false;

        var id = mensagem.EmailOutboxId;
        var numero = mensagem.QuantidadeTentativas + 1;
        var expirada = mensagem.Cancelada || mensagem.DataUtilizacao.HasValue || mensagem.DataExpiracao <= agora;
        var encerrada = expirada || numero > 3;
        var status = expirada ? "CANCELADO" : encerrada ? "FALHOU" : "PROCESSANDO";
        var prazo = agora.AddMinutes(2);
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var alteradas = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE notificacoes.EmailOutbox SET StatusProcessamento = {status},
                    IdentificadorProcessador = {tentativaId}, DataLimiteProcessamento = {prazo},
                    DataInicioProcessamento = {agora}, DataAlteracao = {agora},
                    QuantidadeTentativas = {(encerrada ? mensagem.QuantidadeTentativas : numero)},
                    DataFalha = CASE WHEN {status} = 'FALHOU' THEN {agora} ELSE NULL END
                WHERE EmailOutboxId = {id} AND QuantidadeTentativas = {mensagem.QuantidadeTentativas}
                    AND ((StatusProcessamento = 'PENDENTE' AND COALESCE(DataProximaTentativa, DataAgendada) <= {agora})
                      OR (StatusProcessamento = 'PROCESSANDO' AND DataLimiteProcessamento <= {agora}));
                """, ct);
            if (alteradas != 1)
                return true;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE notificacoes.EmailOutboxTentativas SET Resultado = 'TIMEOUT', DataFim = {agora}
                WHERE EmailOutboxId = {id} AND Resultado = 'INICIADA';
                """, ct);
            if (!encerrada)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT notificacoes.EmailOutboxTentativas (EmailOutboxId, NumeroTentativa, Resultado, DataInicio)
                    VALUES ({id}, {numero}, 'INICIADA', {agora});
                    """, ct);
            await tx.CommitAsync(ct);
        }

        if (encerrada)
            return true;

        var enviado = false;
        try
        {
            using var smtp = new SmtpClient(host, porta) { EnableSsl = true };
            var usuario = configuracao["ConfirmacaoEmail:Smtp:Usuario"];
            if (!string.IsNullOrEmpty(usuario))
                smtp.Credentials = new NetworkCredential(usuario, configuracao["ConfirmacaoEmail:Smtp:Senha"]);

            using var email = new MailMessage(remetente, new MailAddress(Decifrar(chave, id, "destino", mensagem.DestinoCifrado)))
            {
                Subject = Decifrar(chave, id, "assunto", mensagem.AssuntoCifrado),
                Body = Decifrar(chave, id, "corpo", mensagem.CorpoCifrado)
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await smtp.SendMailAsync(email, timeout.Token);
            enviado = true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is SmtpException or FormatException or CryptographicException or OperationCanceledException)
        {
            // A fila guarda apenas o estado da tentativa, sem mensagens do servidor SMTP.
        }

        var fim = DateTime.UtcNow;
        var proxima = fim.AddSeconds(20 * numero);
        var repetir = !enviado && numero < 3 && proxima < mensagem.DataExpiracao;
        status = enviado ? "ENVIADO" : repetir ? "PENDENTE" : "FALHOU";
        var resultado = enviado ? "SUCESSO" : "FALHA";
        await using var conclusao = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.EmailOutbox SET StatusProcessamento = {status}, DataAlteracao = {fim},
                DataEnvio = CASE WHEN {status} = 'ENVIADO' THEN {fim} ELSE NULL END,
                DataFalha = CASE WHEN {status} = 'FALHOU' THEN {fim} ELSE NULL END,
                DataProximaTentativa = CASE WHEN {status} = 'PENDENTE' THEN {proxima} ELSE NULL END,
                IdentificadorProcessador = NULL, DataLimiteProcessamento = NULL
            WHERE EmailOutboxId = {id} AND IdentificadorProcessador = {tentativaId}
                AND StatusProcessamento = 'PROCESSANDO';

            IF @@ROWCOUNT = 1
                UPDATE notificacoes.EmailOutboxTentativas SET Resultado = {resultado}, DataFim = {fim}
                WHERE EmailOutboxId = {id} AND NumeroTentativa = {numero} AND Resultado = 'INICIADA';
            """, ct);
        await conclusao.CommitAsync(ct);
        return true;
    }

    private static string Decifrar(byte[] chave, Guid id, string campo, byte[] envelope)
    {
        if (envelope.Length < 28)
            throw new CryptographicException("Envelope inválido.");
        var texto = new byte[envelope.Length - 28];
        using var aes = new AesGcm(chave, 16);
        aes.Decrypt(envelope.AsSpan(0, 12), envelope.AsSpan(28), envelope.AsSpan(12, 16),
            texto, Encoding.UTF8.GetBytes($"{id:N}:{campo}"));
        return Encoding.UTF8.GetString(texto);
    }
}
