using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

internal static class NotificacaoInterna
{
    internal static Task CriarAsync(ParallelMeDbContext db, Guid usuario, string tipo,
        string titulo, string mensagem, string chaveEvento, CancellationToken ct,
        string? entidadeTipo = null, Guid? entidadeId = null) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT notificacoes.Notificacoes
                (UsuarioId, TipoNotificacaoId, Titulo, Mensagem, Prioridade, ChaveIdempotencia, EntidadeTipo, EntidadeId)
            SELECT {usuario}, t.TipoNotificacaoId, {titulo}, {mensagem}, t.PrioridadePadrao, {chaveEvento},
                {entidadeTipo}, {entidadeId}
            FROM notificacoes.Tipos t
            JOIN notificacoes.ConfiguracoesEventos e ON e.TipoNotificacaoId = t.TipoNotificacaoId
            JOIN notificacoes.Canais c ON c.CanalNotificacaoId = e.CanalNotificacaoId
            WHERE t.Codigo = {tipo} AND t.Ativo = 1 AND c.Codigo = 'APP' AND c.Ativo = 1 AND e.Habilitado = 1
                AND NOT EXISTS (SELECT 1 FROM notificacoes.Notificacoes AS n WITH (UPDLOCK, HOLDLOCK)
                    WHERE n.UsuarioId = {usuario} AND n.ChaveIdempotencia = {chaveEvento});
            """, ct);
}
