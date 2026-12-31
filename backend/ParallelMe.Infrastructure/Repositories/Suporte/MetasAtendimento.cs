using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed record MetaAtendimento(short CategoriaId, string Nome, long Versao, bool Ativa,
    int? MinutosResposta, int? MinutosResolucao, DateTimeOffset? VigenteEm);
public sealed record VersaoMetaAtendimento(long Versao, Guid OperadorId, bool Ativa, int? MinutosResposta,
    int? MinutosResolucao, DateTimeOffset VigenteEm);
public sealed record PrazoChamado(Guid ChamadoId, long NumeroProtocolo, short CategoriaId, string Status,
    DateTimeOffset CriadoEm, DateTimeOffset? RespostaAte, DateTimeOffset? ResolucaoAte, DateTimeOffset? RespondidoEm,
    DateTimeOffset? ResolvidoEm, bool RespostaVencida, bool ResolucaoVencida);
public sealed record ResumoPrazosChamados(int ComMeta, int RespostasVencidas, int ResolucoesVencidas,
    int RespostasNoPrazo, int ResolucoesNoPrazo, int RespostasAtrasadas, int ResolucoesAtrasadas);

public sealed class MetasAtendimento(ParallelMeDbContext db, TriagemSuporte permissoes, TimeProvider relogio)
{
    private const int TamanhoPagina = 30;

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct) => permissoes.PodeAtenderAsync(operador, ct);

    public Task<List<MetaAtendimento>> ListarAsync(int pagina, CancellationToken ct)
        => Metas().OrderBy(m => m.Nome).ThenBy(m => m.CategoriaId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<MetaAtendimento?> ObterAsync(short categoria, CancellationToken ct)
        => Metas().SingleOrDefaultAsync(m => m.CategoriaId == categoria, ct);

    public async Task<List<VersaoMetaAtendimento>?> HistoricoAsync(short categoria, int pagina, CancellationToken ct)
    {
        if (!await Metas().AnyAsync(m => m.CategoriaId == categoria, ct))
            return null;
        return await db.Database.SqlQuery<VersaoMetaAtendimento>($"""
            SELECT Versao, OperadorId, Ativa, MinutosResposta, MinutosResolucao, TODATETIMEOFFSET(VigenteEm, '+00:00') AS VigenteEm
            FROM suporte.MetasAtendimento WHERE CategoriaId = {categoria}
            """).OrderByDescending(m => m.Versao).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<(ResultadoTriagem, MetaAtendimento?)> AlterarAsync(Guid operador, short categoria, long versao,
        int? resposta, int? resolucao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PodeConsultarAsync(operador, ct) || !await permissoes.PodeGerirAsync(operador, ct))
            return (ResultadoTriagem.Proibido, null);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM suporte.Categorias WITH (UPDLOCK,HOLDLOCK)
            WHERE CategoriaSuporteId = {categoria} AND Ativa = 1
            """).AnyAsync(ct))
            return (ResultadoTriagem.NaoEncontrado, null);

        var atual = (await ObterAsync(categoria, ct))!;
        if (atual.Versao != versao)
            return (ResultadoTriagem.Conflito, null);
        if (atual.MinutosResposta == resposta && atual.MinutosResolucao == resolucao)
            return (ResultadoTriagem.Sucesso, atual);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.MetasAtendimento (CategoriaId, OperadorId, Ativa, MinutosResposta, MinutosResolucao)
            VALUES ({categoria}, {operador}, {resposta.HasValue}, {resposta}, {resolucao});
            """, ct);
        var atualizado = await ObterAsync(categoria, ct);
        await tx.CommitAsync(ct);
        return (ResultadoTriagem.Sucesso, atualizado);
    }

    public Task<PrazoChamado?> PrazoAsync(Guid id, Guid? titular, CancellationToken ct)
        => Prazos(titular).SingleOrDefaultAsync(p => p.ChamadoId == id, ct);

    public Task<List<PrazoChamado>> FilaAsync(short? categoria, int pagina, CancellationToken ct)
        => Prazos(null).Where(p => (!categoria.HasValue || p.CategoriaId == categoria) && (p.RespostaVencida || p.ResolucaoVencida))
            .OrderBy(p => p.CriadoEm).ThenBy(p => p.ChamadoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<ResumoPrazosChamados> ResumoAsync(short? categoria, int dias, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        var inicio = agora.AddDays(-dias);
        return db.Database.SqlQuery<ResumoPrazosChamados>($"""
            SELECT COUNT(*) AS ComMeta,
                COUNT(CASE WHEN RespondidoEm IS NULL AND RespostaAte < {agora} AND Status NOT IN ('RESOLVIDO','ENCERRADO') THEN 1 END) AS RespostasVencidas,
                COUNT(CASE WHEN ResolvidoEm IS NULL AND ResolucaoAte < {agora} AND Status NOT IN ('RESOLVIDO','ENCERRADO') THEN 1 END) AS ResolucoesVencidas,
                COUNT(CASE WHEN RespondidoEm <= RespostaAte THEN 1 END) AS RespostasNoPrazo,
                COUNT(CASE WHEN ResolvidoEm <= ResolucaoAte THEN 1 END) AS ResolucoesNoPrazo,
                COUNT(CASE WHEN RespondidoEm > RespostaAte THEN 1 END) AS RespostasAtrasadas,
                COUNT(CASE WHEN ResolvidoEm > ResolucaoAte THEN 1 END) AS ResolucoesAtrasadas
            FROM suporte.PrazosChamados
            WHERE DataCriacao >= {inicio} AND RespostaAte IS NOT NULL AND ({categoria} IS NULL OR CategoriaId = {categoria})
            """).SingleAsync(ct);
    }

    private IQueryable<MetaAtendimento> Metas() => db.Database.SqlQueryRaw<MetaAtendimento>("""
        SELECT c.CategoriaSuporteId AS CategoriaId, c.Nome, COALESCE(m.Versao, CONVERT(bigint, 0)) AS Versao,
            COALESCE(m.Ativa, CONVERT(bit, 0)) AS Ativa, m.MinutosResposta, m.MinutosResolucao,
            TODATETIMEOFFSET(m.VigenteEm, '+00:00') AS VigenteEm
        FROM suporte.Categorias c OUTER APPLY (
            SELECT TOP (1) Versao, Ativa, MinutosResposta, MinutosResolucao, VigenteEm
            FROM suporte.MetasAtendimento m WHERE m.CategoriaId = c.CategoriaSuporteId
            ORDER BY Versao DESC
        ) m WHERE c.Ativa = 1
        """);

    private IQueryable<PrazoChamado> Prazos(Guid? titular)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        return db.Database.SqlQuery<PrazoChamado>($"""
            SELECT ChamadoId, NumeroProtocolo, CategoriaId, Status, TODATETIMEOFFSET(DataCriacao, '+00:00') AS CriadoEm,
                TODATETIMEOFFSET(RespostaAte, '+00:00') AS RespostaAte, TODATETIMEOFFSET(ResolucaoAte, '+00:00') AS ResolucaoAte,
                TODATETIMEOFFSET(RespondidoEm, '+00:00') AS RespondidoEm, TODATETIMEOFFSET(ResolvidoEm, '+00:00') AS ResolvidoEm,
                CONVERT(bit, CASE WHEN RespondidoEm IS NULL AND RespostaAte < {agora} AND Status NOT IN ('RESOLVIDO','ENCERRADO') THEN 1 ELSE 0 END) AS RespostaVencida,
                CONVERT(bit, CASE WHEN ResolvidoEm IS NULL AND ResolucaoAte < {agora} AND Status NOT IN ('RESOLVIDO','ENCERRADO') THEN 1 ELSE 0 END) AS ResolucaoVencida
            FROM suporte.PrazosChamados WHERE {titular} IS NULL OR UsuarioSolicitanteId = {titular}
            """);
    }
}
