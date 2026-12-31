using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed record PrioridadeChamado(Guid ChamadoId, string Prioridade, string Status, long Versao);
public sealed record PrioridadeAnterior(long Versao, string Anterior, string Nova, string Motivo, DateTime AlteradaEm);
public sealed record ChamadoPrioritario(Guid ChamadoId, long NumeroProtocolo, string Assunto, string Prioridade,
    string Status, DateTime DataAtualizacao, int Peso);
public sealed record ChamadoAcompanhado(Guid ChamadoId, DateTime? SeguidoEm)
{
    public bool Seguindo => SeguidoEm.HasValue;
}

public sealed class PrioridadesAtendimento(ParallelMeDbContext db)
{
    private const string Atender = "SUPORTE.ATENDER";
    private const string Gerir = "SUPORTE.GERIR_FILA";

    public Task<bool> PermitidoAsync(Guid operador, CancellationToken ct) => PermitidoAsync(operador, Atender, ct);

    public Task<PrioridadeChamado?> PrioridadeAsync(Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<PrioridadeChamado>($"""
            SELECT c.ChamadoId, c.Prioridade, s.Codigo AS Status, COALESCE(h.Versao, CONVERT(bigint, 0)) AS Versao
            FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            OUTER APPLY (SELECT TOP(1) Versao FROM suporte.HistoricoPrioridades
                WHERE ChamadoId = c.ChamadoId ORDER BY Versao DESC) h
            WHERE c.ChamadoId = {id}
            """).SingleOrDefaultAsync(ct);

    public async Task<List<PrioridadeAnterior>?> HistoricoAsync(Guid id, int pagina, CancellationToken ct)
    {
        if (!await ExisteAsync(id, ct))
            return null;
        return await db.Database.SqlQuery<PrioridadeAnterior>($"""
            SELECT Versao, Anterior, Nova, Motivo, AlteradaEm FROM suporte.HistoricoPrioridades WHERE ChamadoId = {id}
            """).OrderByDescending(h => h.Versao).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public Task<List<ChamadoPrioritario>> FilaAsync(string? prioridade, int pagina, CancellationToken ct) =>
        Chamados().Where(c => c.Status != "ENCERRADO" && c.Status != "RESOLVIDO" &&
            (prioridade == null || c.Prioridade == prioridade))
            .OrderByDescending(c => c.Peso).ThenBy(c => c.DataAtualizacao).ThenBy(c => c.ChamadoId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<ChamadoPrioritario>> AcompanhadosAsync(Guid operador, int pagina, CancellationToken ct)
    {
        var seguidos = db.Database.SqlQuery<Guid>($"""
            SELECT ChamadoId AS [Value] FROM suporte.ChamadosAcompanhados WHERE OperadorId = {operador}
            """);
        return Chamados().Where(c => seguidos.Contains(c.ChamadoId)).OrderByDescending(c => c.DataAtualizacao)
            .ThenBy(c => c.ChamadoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public Task<ChamadoAcompanhado?> AcompanhamentoAsync(Guid operador, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<ChamadoAcompanhado>($"""
            SELECT c.ChamadoId, a.SeguidoEm FROM suporte.Chamados c
            LEFT JOIN suporte.ChamadosAcompanhados a ON a.ChamadoId = c.ChamadoId AND a.OperadorId = {operador}
            WHERE c.ChamadoId = {id}
            """).SingleOrDefaultAsync(ct);

    public async Task<ResultadoAtendimento> AlterarPrioridadeAsync(Guid operador, Guid id, string prioridade, long versao,
        string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PermitidoAsync(operador, ct) || !await PermitidoAsync(operador, Gerir, ct))
            return ResultadoAtendimento.Proibido;
        if (!await BloquearAsync(id, ct))
            return ResultadoAtendimento.NaoEncontrado;

        var atual = await PrioridadeAsync(id, ct);
        if (atual is null || atual.Versao != versao || atual.Status is "RESOLVIDO" or "ENCERRADO")
            return ResultadoAtendimento.TransicaoInvalida;
        if (atual.Prioridade == prioridade)
            return ResultadoAtendimento.Sucesso;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE suporte.Chamados SET Prioridade = {prioridade} WHERE ChamadoId = {id};
            INSERT suporte.HistoricoPrioridades (ChamadoId, OperadorId, Anterior, Nova, Motivo)
            VALUES ({id}, {operador}, {atual.Prioridade}, {prioridade}, {motivo});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoAtendimento.Sucesso;
    }

    public async Task<ResultadoAtendimento> SeguirAsync(Guid operador, Guid id, bool seguir, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PermitidoAsync(operador, ct))
            return ResultadoAtendimento.Proibido;
        if (!await BloquearAsync(id, ct))
            return ResultadoAtendimento.NaoEncontrado;

        if (seguir)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.ChamadosAcompanhados (OperadorId, ChamadoId)
                SELECT {operador}, {id} WHERE NOT EXISTS (
                    SELECT 1 FROM suporte.ChamadosAcompanhados WHERE OperadorId = {operador} AND ChamadoId = {id});
                """, ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE suporte.ChamadosAcompanhados WHERE OperadorId = {operador} AND ChamadoId = {id};
                """, ct);

        await tx.CommitAsync(ct);
        return ResultadoAtendimento.Sucesso;
    }

    private Task<bool> BloquearAsync(Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM suporte.Chamados WITH (UPDLOCK,HOLDLOCK) WHERE ChamadoId = {id}").AnyAsync(ct);

    private Task<bool> ExisteAsync(Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM suporte.Chamados WHERE ChamadoId = {id}").AnyAsync(ct);

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private IQueryable<ChamadoPrioritario> Chamados() => db.Database.SqlQueryRaw<ChamadoPrioritario>("""
        SELECT c.ChamadoId, c.NumeroProtocolo, c.Assunto, c.Prioridade, s.Codigo AS Status, c.DataAtualizacao,
            CASE c.Prioridade WHEN 'CRITICA' THEN 4 WHEN 'ALTA' THEN 3 WHEN 'NORMAL' THEN 2 ELSE 1 END AS Peso
        FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
        """);
}
