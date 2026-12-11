using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Notificacoes;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Abstractions.Notificacoes.StatusMonitorEmail;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed class MonitorEmailTransacional(ParallelMeDbContext db) : IMonitorEmailTransacional
{
    private const int TamanhoPagina = 30;
    private const string Permissao = "NOTIFICACOES.CONSULTAR_ENTREGAS_EMAIL";

    private IQueryable<EntregaEmail> Entregas() => db.Database.SqlQueryRaw<EntregaEmail>("""
        SELECT EmailOutboxId, TipoMensagem AS Tipo, StatusProcessamento AS Status,
            QuantidadeTentativas AS Tentativas, DataCriacao, DataAgendada, DataProximaTentativa, DataEnvio, DataFalha
        FROM notificacoes.EmailOutbox
        """);

    public Task<ResultadoMonitorEmail<IReadOnlyList<EntregaEmail>>> ListarAsync(Guid operador, string? status,
        string? tipo, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<EntregaEmail>>(operador, async () =>
        {
            var dados = await Entregas().Where(e => (status == null || e.Status == status) && (tipo == null || e.Tipo == tipo))
                .OrderByDescending(e => e.DataCriacao).ThenByDescending(e => e.EmailOutboxId)
                .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
            return new(Sucesso, dados);
        }, ct);

    public Task<ResultadoMonitorEmail<EntregaEmail>> ObterAsync(Guid operador, Guid id, CancellationToken ct)
        => ConsultarAsync<EntregaEmail>(operador, async () =>
        {
            var item = await Entregas().SingleOrDefaultAsync(e => e.EmailOutboxId == id, ct);
            return item is null ? new(NaoEncontrado) : new(Sucesso, item);
        }, ct);

    public Task<ResultadoMonitorEmail<IReadOnlyList<TentativaEmail>>> TentativasAsync(
        Guid operador, Guid id, int pagina, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<TentativaEmail>>(operador, async () =>
        {
            if (!await Entregas().AnyAsync(e => e.EmailOutboxId == id, ct))
                return new(NaoEncontrado);

            var dados = await db.Database.SqlQuery<TentativaEmail>($"""
                SELECT NumeroTentativa, Resultado, DataInicio, DataFim
                FROM notificacoes.EmailOutboxTentativas WHERE EmailOutboxId = {id}
                ORDER BY NumeroTentativa OFFSET {(pagina - 1) * TamanhoPagina} ROWS
                    FETCH NEXT {TamanhoPagina} ROWS ONLY
                """).ToListAsync(ct);
            return new(Sucesso, dados);
        }, ct);

    public Task<ResultadoMonitorEmail<IReadOnlyList<TotalEntregaEmail>>> ResumoAsync(Guid operador, int horas, CancellationToken ct)
        => ConsultarAsync<IReadOnlyList<TotalEntregaEmail>>(operador, async () =>
        {
            var dados = await db.Database.SqlQuery<TotalEntregaEmail>($"""
                SELECT s.Status, COUNT_BIG(e.EmailOutboxId) AS Total
                FROM (VALUES ('PENDENTE'),('PROCESSANDO'),('ENVIADO'),('FALHOU'),('CANCELADO')) s(Status)
                LEFT JOIN notificacoes.EmailOutbox e ON e.StatusProcessamento = s.Status
                    AND e.DataCriacao >= DATEADD(hour, {-horas}, SYSUTCDATETIME())
                GROUP BY s.Status ORDER BY s.Status
                """).ToListAsync(ct);
            return new(Sucesso, dados);
        }, ct);

    private async Task<ResultadoMonitorEmail<T>> ConsultarAsync<T>(Guid operador, Func<Task<ResultadoMonitorEmail<T>>> consulta,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Permissao})
            """).AnyAsync(ct))
            return new(Proibido);

        var resultado = await consulta();
        await tx.CommitAsync(ct);
        return resultado;
    }
}
