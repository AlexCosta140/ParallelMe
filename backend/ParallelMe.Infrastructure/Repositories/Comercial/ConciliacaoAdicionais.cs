using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record CasoAdicional(Guid TransacaoId, Guid UsuarioId, string TipoOrigem, decimal Valor, string Moeda,
    DateTimeOffset AbertaEm, Guid? OperadorId, byte[] VersaoRegistro, string Estado);
public sealed record SituacaoAdicional(Guid TransacaoId, string TipoOrigem, decimal Valor, string Moeda,
    DateTimeOffset AbertaEm, string Estado);
public sealed record EventoCasoAdicional(long EventoId, Guid OperadorId, string Tipo, string? Anotacao, DateTimeOffset CriadoEm);
public sealed record EstornoCasoAdicional(Guid Id, string Estado, decimal Valor, DateTimeOffset SolicitadoEm, DateTimeOffset? ConcluidoEm);
public sealed record ResumoConciliacaoAdicionais(int Pendentes, int EmAnalise, int EmEstorno, int EstornosFalhos, int Resolvidas);

public sealed class ConciliacaoAdicionais(ParallelMeDbContext db)
{
    private const string Consultar = "FINANCEIRO.CONSULTAR_CONCILIACAO_ADICIONAIS";
    private const string Gerir = "FINANCEIRO.GERIR_CONCILIACAO_ADICIONAIS";

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct)
        => PermitidoAsync(db, operador, Consultar, ct);

    internal static async Task<bool> PodeGerirAsync(ParallelMeDbContext db, Guid operador, CancellationToken ct)
        => await PermitidoAsync(db, operador, Consultar, ct) && await PermitidoAsync(db, operador, Gerir, ct);

    public Task<List<CasoAdicional>> FilaAsync(string? estado, bool? atribuidas, int pagina, CancellationToken ct)
        => Casos().Where(c => (estado == null ? c.Estado != "RESOLVIDA" : c.Estado == estado) &&
                (atribuidas == null || (c.OperadorId != null) == atribuidas))
            .OrderBy(c => c.AbertaEm).ThenBy(c => c.TransacaoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<CasoAdicional?> ObterAsync(Guid id, CancellationToken ct)
        => Casos().SingleOrDefaultAsync(c => c.TransacaoId == id, ct);

    public Task<SituacaoAdicional?> DoTitularAsync(Guid usuario, Guid id, CancellationToken ct)
        => Casos().Where(c => c.TransacaoId == id && c.UsuarioId == usuario)
            .Select(c => new SituacaoAdicional(c.TransacaoId, c.TipoOrigem, c.Valor, c.Moeda, c.AbertaEm, c.Estado))
            .SingleOrDefaultAsync(ct);

    public Task<ResumoConciliacaoAdicionais> ResumoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<ResumoConciliacaoAdicionais>("""
            SELECT COUNT(CASE WHEN Estado = 'PENDENTE' THEN 1 END) AS Pendentes,
                COUNT(CASE WHEN Estado = 'EM_ANALISE' THEN 1 END) AS EmAnalise,
                COUNT(CASE WHEN Estado = 'EM_ESTORNO' THEN 1 END) AS EmEstorno,
                COUNT(CASE WHEN Estado = 'ESTORNO_FALHOU' THEN 1 END) AS EstornosFalhos,
                COUNT(CASE WHEN Estado = 'RESOLVIDA' THEN 1 END) AS Resolvidas
            FROM pagamentos.SituacaoConciliacoesAdicionais
            """).SingleAsync(ct);

    public async Task<List<EventoCasoAdicional>?> HistoricoAsync(Guid id, int pagina, CancellationToken ct)
    {
        if (!await Casos().AnyAsync(c => c.TransacaoId == id, ct))
            return null;
        return await db.Database.SqlQuery<EventoCasoAdicional>($"""
            SELECT EventoId, OperadorId, Tipo, Anotacao, TODATETIMEOFFSET(CriadoEm, '+00:00') AS CriadoEm
            FROM pagamentos.EventosConciliacaoAdicional WHERE TransacaoId = {id}
            """).OrderByDescending(e => e.EventoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public async Task<List<EstornoCasoAdicional>?> EstornosAsync(Guid id, int pagina, CancellationToken ct)
    {
        if (!await Casos().AnyAsync(c => c.TransacaoId == id, ct))
            return null;
        return await db.Database.SqlQuery<EstornoCasoAdicional>($"""
            SELECT ReembolsoId AS Id, StatusReembolso AS Estado, Valor, TODATETIMEOFFSET(DataSolicitacao, '+00:00') AS SolicitadoEm,
                TODATETIMEOFFSET(DataConclusao, '+00:00') AS ConcluidoEm
            FROM pagamentos.Reembolsos WHERE TransacaoId = {id}
            """).OrderByDescending(r => r.SolicitadoEm).ThenBy(r => r.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public async Task<(ResultadoFinanceiro, CasoAdicional?)> AtribuirAsync(Guid operador, Guid id, bool assumir,
        byte[] versao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PodeGerirAsync(db, operador, ct))
            return (ResultadoFinanceiro.Proibido, null);
        var caso = await BloquearAsync(db, id, ct);
        if (caso is null)
            return (ResultadoFinanceiro.NaoEncontrado, null);
        if (caso.Estado == "RESOLVIDA" || !caso.VersaoRegistro.AsSpan().SequenceEqual(versao) ||
            caso.OperadorId.HasValue && caso.OperadorId != operador)
            return (ResultadoFinanceiro.Conflito, null);

        Guid? responsavel = assumir ? operador : null;
        if (caso.OperadorId == responsavel)
            return (ResultadoFinanceiro.Sucesso, caso);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE pagamentos.ConciliacoesAdicionais SET OperadorId = {responsavel} WHERE TransacaoId = {id};
            INSERT pagamentos.EventosConciliacaoAdicional (TransacaoId, OperadorId, Tipo)
            VALUES ({id}, {operador}, {(assumir ? "ASSUMIU" : "LIBEROU")});
            """, ct);
        var atualizado = await ObterAsync(id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, atualizado);
    }

    public async Task<ResultadoFinanceiro> AnotarAsync(Guid operador, Guid id, Guid chave, string anotacao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PodeGerirAsync(db, operador, ct))
            return ResultadoFinanceiro.Proibido;
        var caso = await BloquearAsync(db, id, ct);
        if (caso is null)
            return ResultadoFinanceiro.NaoEncontrado;
        var anterior = await db.Database.SqlQuery<EventoCasoAdicional>($"""
            SELECT EventoId, OperadorId, Tipo, Anotacao, TODATETIMEOFFSET(CriadoEm, '+00:00') AS CriadoEm
            FROM pagamentos.EventosConciliacaoAdicional WHERE TransacaoId = {id} AND ChaveAnotacao = {chave}
            """).SingleOrDefaultAsync(ct);
        if (anterior is not null)
            return anterior.OperadorId == operador && anterior.Anotacao == anotacao
                ? ResultadoFinanceiro.Sucesso : ResultadoFinanceiro.Conflito;
        if (caso.OperadorId != operador || caso.Estado == "RESOLVIDA")
            return ResultadoFinanceiro.Conflito;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.EventosConciliacaoAdicional (TransacaoId, OperadorId, Tipo, Anotacao, ChaveAnotacao)
            VALUES ({id}, {operador}, 'ANOTACAO', {anotacao}, {chave});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoFinanceiro.Sucesso;
    }

    internal static async Task<ResultadoFinanceiro> ValidarEstornoAsync(ParallelMeDbContext db, Guid operador, Guid id, CancellationToken ct)
    {
        var caso = await BloquearAsync(db, id, ct);
        if (caso is null)
            return ResultadoFinanceiro.NaoEncontrado;
        return caso.OperadorId == operador ? ResultadoFinanceiro.Sucesso : ResultadoFinanceiro.Conflito;
    }

    internal static Task<int> RegistrarSeSemBeneficioAsync(ParallelMeDbContext db, Guid id, CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.ConciliacoesAdicionais (TransacaoId)
            SELECT {id}
            WHERE (EXISTS (SELECT 1 FROM armazenamento.ComprasEspacoWeb WHERE TransacaoId = {id} AND Estado = 'SEM_COTA')
                OR EXISTS (SELECT 1 FROM assinaturas.ComprasVagasWeb WHERE TransacaoId = {id} AND Estado = 'SEM_VAGAS'))
                AND NOT EXISTS (SELECT 1 FROM pagamentos.ConciliacoesAdicionais WITH (UPDLOCK,HOLDLOCK) WHERE TransacaoId = {id});
            """, ct);

    private static Task<bool> PermitidoAsync(ParallelMeDbContext db, Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private static async Task<CasoAdicional?> BloquearAsync(ParallelMeDbContext db, Guid id, CancellationToken ct)
    {
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM pagamentos.ConciliacoesAdicionais WITH (UPDLOCK,HOLDLOCK) WHERE TransacaoId = {id}
            """).AnyAsync(ct))
            return null;
        return await new ConciliacaoAdicionais(db).ObterAsync(id, ct);
    }

    private IQueryable<CasoAdicional> Casos() => db.Database.SqlQueryRaw<CasoAdicional>("""
        SELECT TransacaoId, UsuarioId, TipoOrigem, Valor, Moeda, TODATETIMEOFFSET(AbertaEm, '+00:00') AS AbertaEm,
            OperadorId, VersaoRegistro, Estado FROM pagamentos.SituacaoConciliacoesAdicionais
        """);
}
