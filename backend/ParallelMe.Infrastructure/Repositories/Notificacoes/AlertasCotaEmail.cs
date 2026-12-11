using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed class AlertasCotaEmail(ParallelMeDbContext db, ConfirmacaoEmail confirmacao) : IAlertasCotaEmail
{
    internal const string TipoMensagem = "ALERTA_COTA_ARMAZENAMENTO";
    private sealed record Destino(Guid NotificacaoId, Guid UsuarioId, string Email, string Titulo, string Mensagem);

    public async Task<IReadOnlyList<PreferenciaAlertaCotaEmail>> ConsultarAsync(Guid usuario, CancellationToken ct)
        => await db.Database.SqlQuery<PreferenciaAlertaCotaEmail>($"""
            SELECT e.Codigo AS Tipo, e.Habilitado AS HabilitadoNoSistema,
                CONVERT(bit, COALESCE(p.Habilitada, 0)) AS Inscrito
            FROM notificacoes.EventosCotaEmail e
            LEFT JOIN notificacoes.PreferenciasUsuario p ON p.TipoNotificacaoId = e.TipoNotificacaoId
                AND p.CanalNotificacaoId = e.CanalNotificacaoId AND p.UsuarioId = {usuario}
            ORDER BY e.TipoNotificacaoId
            """).ToListAsync(ct);

    public async Task<IReadOnlyList<PreferenciaAlertaCotaEmail>> AlterarAsync(Guid usuario, bool inscrever, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK)
            WHERE UsuarioId = {usuario} AND StatusConta = 2 AND EmailConfirmado = 1
            """).AnyAsync(ct))
            return [];

        if (inscrever)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE p SET Habilitada = 1, DataAlteracao = SYSUTCDATETIME()
                FROM notificacoes.PreferenciasUsuario p
                JOIN notificacoes.EventosCotaEmail e ON e.TipoNotificacaoId = p.TipoNotificacaoId
                    AND e.CanalNotificacaoId = p.CanalNotificacaoId
                WHERE p.UsuarioId = {usuario} AND p.Habilitada = 0;

                INSERT notificacoes.PreferenciasUsuario (UsuarioId, TipoNotificacaoId, CanalNotificacaoId, Habilitada)
                SELECT {usuario}, e.TipoNotificacaoId, e.CanalNotificacaoId, 1
                FROM notificacoes.EventosCotaEmail e
                WHERE NOT EXISTS (SELECT 1 FROM notificacoes.PreferenciasUsuario p
                    WHERE p.UsuarioId = {usuario} AND p.TipoNotificacaoId = e.TipoNotificacaoId
                        AND p.CanalNotificacaoId = e.CanalNotificacaoId);
                """, ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE p SET Habilitada = 0, DataAlteracao = SYSUTCDATETIME()
                FROM notificacoes.PreferenciasUsuario p
                JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = p.TipoNotificacaoId
                JOIN notificacoes.Canais c ON c.CanalNotificacaoId = p.CanalNotificacaoId
                WHERE p.UsuarioId = {usuario} AND c.Codigo = 'EMAIL' AND p.Habilitada = 1
                    AND t.Codigo IN ('ARMAZENAMENTO_70','ARMAZENAMENTO_85','ARMAZENAMENTO_95','ARMAZENAMENTO_100');
                """, ct);
        var dados = await ConsultarAsync(usuario, ct);
        await tx.CommitAsync(ct);
        return dados;
    }

    public async Task<int> EnfileirarAsync(CancellationToken ct)
    {
        var destinos = await db.Database.SqlQueryRaw<Destino>("""
            SELECT TOP (100) d.NotificacaoId, d.UsuarioId, d.Email, d.Titulo, d.Mensagem
            FROM notificacoes.DestinosAlertasCotaEmail d
            WHERE d.DataExpiracao > SYSUTCDATETIME()
                AND NOT EXISTS (SELECT 1 FROM notificacoes.EmailOutbox e WHERE e.EmailOutboxId = d.NotificacaoId)
            ORDER BY d.DataCriacao, d.NotificacaoId
            """).ToListAsync(ct);
        if (destinos.Count == 0)
            return 0;

        var chave = confirmacao.LerChave("ConfirmacaoEmail:ChaveOutbox");
        var enfileirados = 0;
        foreach (var d in destinos)
        {
            var id = d.NotificacaoId;
            var destino = ConfirmacaoEmail.Cifrar(chave, id, "destino", d.Email);
            var assunto = ConfirmacaoEmail.Cifrar(chave, id, "assunto", d.Titulo);
            var mensagem = ConfirmacaoEmail.Cifrar(chave, id, "corpo", d.Mensagem);
            enfileirados += await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT notificacoes.EmailOutbox (EmailOutboxId, UsuarioId, TipoMensagem,
                    ChaveIdempotencia, DestinoCifrado, AssuntoCifrado, CorpoCifrado, VersaoChaveCifragem)
                SELECT d.NotificacaoId, d.UsuarioId, {TipoMensagem}, {($"cota-email:{id:N}")},
                    {destino}, {assunto}, {mensagem}, {ConfirmacaoEmail.VersaoChave}
                FROM notificacoes.DestinosAlertasCotaEmail d
                WHERE d.NotificacaoId = {id} AND d.UsuarioId = {d.UsuarioId} AND d.Email = {d.Email}
                    AND d.DataExpiracao > SYSUTCDATETIME()
                    AND NOT EXISTS (SELECT 1 FROM notificacoes.EmailOutbox e WITH (UPDLOCK,HOLDLOCK)
                        WHERE e.EmailOutboxId = {id});
                """, ct);
        }

        return enfileirados;
    }

    internal static Task<bool> DestinoAtualAsync(ParallelMeDbContext db, Guid notificacao, string email, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM notificacoes.DestinosAlertasCotaEmail
            WHERE NotificacaoId = {notificacao} AND Email = {email} AND DataExpiracao > SYSUTCDATETIME()
            """).AnyAsync(ct);
}
