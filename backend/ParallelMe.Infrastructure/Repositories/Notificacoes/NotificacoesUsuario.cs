using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Application.DTOs.Notificacoes;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed class NotificacoesUsuario(ParallelMeDbContext db) : INotificacoesUsuario
{
    private const int TamanhoPagina = 30;

    public async Task<IReadOnlyList<NotificacaoUsuario>> ListarAsync(Guid usuario, int pagina, bool somenteNaoLidas,
        bool arquivadas, CancellationToken ct) =>
        await db.Database.SqlQuery<NotificacaoUsuario>($"""
            SELECT n.NotificacaoId, t.Codigo AS Tipo, n.Titulo, n.Mensagem, n.Prioridade,
                n.EntidadeTipo, n.EntidadeId, n.Lida, n.DataLeitura, n.Arquivada, n.DataCriacao
            FROM notificacoes.Notificacoes n JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = n.TipoNotificacaoId
            WHERE n.UsuarioId = {usuario} AND n.Arquivada = {arquivadas}
                AND ({somenteNaoLidas} = 0 OR n.Lida = 0)
                AND (n.DataExpiracao IS NULL OR n.DataExpiracao > SYSUTCDATETIME())
            """).OrderByDescending(n => n.DataCriacao).ThenBy(n => n.NotificacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<int> ContarNaoLidasAsync(Guid usuario, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM notificacoes.Notificacoes
            WHERE UsuarioId = {usuario} AND Arquivada = 0 AND Lida = 0
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME())
            """).SingleAsync(ct);

    public async Task<bool> MarcarLidaAsync(Guid usuario, Guid id, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.Notificacoes SET Lida = 1, DataLeitura = COALESCE(DataLeitura, SYSUTCDATETIME())
            WHERE UsuarioId = {usuario} AND NotificacaoId = {id}
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME());
            """, ct) == 1;

    public async Task<bool> ArquivarAsync(Guid usuario, Guid id, bool arquivar, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE notificacoes.Notificacoes SET Arquivada = {arquivar}
            WHERE UsuarioId = {usuario} AND NotificacaoId = {id}
                AND (DataExpiracao IS NULL OR DataExpiracao > SYSUTCDATETIME());
            """, ct) == 1;
}
