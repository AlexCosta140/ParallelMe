using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public enum ResultadoTriagem { Sucesso, Proibido, NaoEncontrado, Conflito, AtendenteIndisponivel }

public sealed record ChamadoTriagem(Guid ChamadoId, long NumeroProtocolo, Guid UsuarioSolicitanteId, string Assunto,
    string DescricaoInicial, string Status, DateTimeOffset DataAtualizacao, Guid? ResponsavelId, bool SemAtendente, long VersaoAtribuicao);

public sealed record AtendenteSuporte(Guid UsuarioId, string Nome);
public sealed record TotalTriagem(string Status, long Total, long SemAtendente, long Meus);
public sealed record AtribuicaoSuporte(long AtribuicaoId, Guid OperadorId, Guid? ResponsavelAnteriorId, Guid? ResponsavelId, DateTimeOffset DataEvento);
public sealed record AvaliacaoSuporte(int Estrelas, DateTimeOffset AvaliadoEm);
public sealed record SituacaoAvaliacao(bool PodeAvaliar, AvaliacaoSuporte? Avaliacao);
public sealed record ResumoAvaliacao(long Total, decimal? Media, long Uma, long Duas, long Tres, long Quatro, long Cinco);

public sealed class TriagemSuporte(ParallelMeDbContext db, TimeProvider relogio)
{
    private const string Atender = "SUPORTE.ATENDER";
    private const string Gerir = "SUPORTE.GERIR_FILA";
    private const int TamanhoPagina = 30;
    private sealed record EstadoAvaliacao(string Status, int? Estrelas, DateTimeOffset? AvaliadoEm);

    public Task<bool> PodeAtenderAsync(Guid operador, CancellationToken ct) => PermitidoAsync(operador, Atender, ct);
    public Task<bool> PodeGerirAsync(Guid operador, CancellationToken ct) => PermitidoAsync(operador, Gerir, ct);

    public Task<List<ChamadoTriagem>> FilaAsync(Guid operador, string? status, string? atribuicao, int pagina, CancellationToken ct)
        => Chamados().Where(c =>
                (status == null ? c.Status != "RESOLVIDO" && c.Status != "ENCERRADO" : c.Status == status) &&
                (atribuicao == null || (atribuicao == "SEM_ATENDENTE" && c.SemAtendente) ||
                    (atribuicao == "MEUS" && c.ResponsavelId == operador)))
            .OrderBy(c => c.DataAtualizacao).ThenBy(c => c.ChamadoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<List<TotalTriagem>> ResumoAsync(Guid operador, CancellationToken ct)
        => db.Database.SqlQuery<TotalTriagem>($"""
            SELECT Status, COUNT_BIG(*) AS Total,
                COUNT_BIG(CASE WHEN SemAtendente = 1 THEN 1 END) AS SemAtendente,
                COUNT_BIG(CASE WHEN ResponsavelId = {operador} THEN 1 END) AS Meus
            FROM suporte.FilaAtendimento GROUP BY Status
            """).OrderBy(r => r.Status).ToListAsync(ct);

    public Task<ChamadoTriagem?> ObterAsync(Guid id, CancellationToken ct)
        => Chamados().SingleOrDefaultAsync(c => c.ChamadoId == id, ct);

    public Task<List<AtendenteSuporte>> AtendentesAsync(int pagina, CancellationToken ct)
        => db.Database.SqlQuery<AtendenteSuporte>($"""
            SELECT DISTINCT a.UsuarioId, CONCAT(u.Nome, N' ', u.Sobrenome) AS Nome
            FROM admin.Administradores a JOIN usuarios.Usuarios u ON u.UsuarioId = a.UsuarioId
            CROSS APPLY admin.PermissaoAtiva(a.UsuarioId, {Atender}) p
            """).OrderBy(a => a.Nome).ThenBy(a => a.UsuarioId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<List<AtribuicaoSuporte>?> HistoricoAsync(Guid id, int pagina, CancellationToken ct)
    {
        if (!await Chamados().AnyAsync(c => c.ChamadoId == id, ct))
            return null;
        return await db.Database.SqlQuery<AtribuicaoSuporte>($"""
            SELECT AtribuicaoId, OperadorId, ResponsavelAnteriorId, ResponsavelId,
                TODATETIMEOFFSET(DataEvento, '+00:00') AS DataEvento
            FROM suporte.AtribuicoesChamado WHERE ChamadoId = {id}
            """).OrderByDescending(h => h.AtribuicaoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);
    }

    public async Task<(ResultadoTriagem Resultado, ChamadoTriagem? Chamado)> AtribuirAsync(Guid operador, Guid id,
        Guid? destino, long versao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PodeAtenderAsync(operador, ct))
            return (ResultadoTriagem.Proibido, null);
        if (!await BloquearChamadoAsync(id, null, ct))
            return (ResultadoTriagem.NaoEncontrado, null);

        var chamado = (await ObterAsync(id, ct))!;
        var exigeGestor = (destino.HasValue && destino != operador) ||
            (!chamado.SemAtendente && chamado.ResponsavelId != operador) ||
            (!destino.HasValue && chamado.ResponsavelId.HasValue && chamado.ResponsavelId != operador);
        if (exigeGestor && !await PodeGerirAsync(operador, ct))
            return (ResultadoTriagem.Proibido, null);
        if (chamado.VersaoAtribuicao != versao)
            return (ResultadoTriagem.Conflito, null);
        if (chamado.ResponsavelId == destino)
            return (ResultadoTriagem.Sucesso, chamado);
        if (chamado.Status == "ENCERRADO")
            return (ResultadoTriagem.Conflito, null);
        if (destino is Guid responsavel && !await PodeAtenderAsync(responsavel, ct))
            return (ResultadoTriagem.AtendenteIndisponivel, null);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.AtribuicoesChamado (ChamadoId, OperadorId, ResponsavelAnteriorId, ResponsavelId)
            VALUES ({id}, {operador}, {chamado.ResponsavelId}, {destino});
            """, ct);
        var atualizado = await ObterAsync(id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoTriagem.Sucesso, atualizado);
    }

    public async Task<SituacaoAvaliacao?> SituacaoAsync(Guid usuario, Guid id, CancellationToken ct)
    {
        var estado = await db.Database.SqlQuery<EstadoAvaliacao>($"""
            SELECT s.Codigo AS Status, a.Estrelas, TODATETIMEOFFSET(a.AvaliadoEm, '+00:00') AS AvaliadoEm
            FROM suporte.Chamados c
            JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            LEFT JOIN suporte.AvaliacoesChamado a ON a.ChamadoId = c.ChamadoId
            WHERE c.ChamadoId = {id} AND c.UsuarioSolicitanteId = {usuario}
            """).SingleOrDefaultAsync(ct);
        if (estado is null)
            return null;
        var avaliacao = estado.Estrelas is int estrelas && estado.AvaliadoEm is { } avaliadoEm
            ? new AvaliacaoSuporte(estrelas, avaliadoEm) : null;
        return new(avaliacao is null && PodeAvaliar(estado.Status), avaliacao);
    }

    public async Task<(ResultadoTriagem Resultado, AvaliacaoSuporte? Avaliacao)> AvaliarAsync(Guid usuario, Guid id, int estrelas, CancellationToken ct)
    {
        if (estrelas is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(estrelas));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await BloquearChamadoAsync(id, usuario, ct))
            return (ResultadoTriagem.NaoEncontrado, null);
        var situacao = (await SituacaoAsync(usuario, id, ct))!;
        if (situacao.Avaliacao is { } anterior)
            return anterior.Estrelas == estrelas ? (ResultadoTriagem.Sucesso, anterior) : (ResultadoTriagem.Conflito, null);
        if (!situacao.PodeAvaliar)
            return (ResultadoTriagem.Conflito, null);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT suporte.AvaliacoesChamado (ChamadoId, Estrelas) VALUES ({id}, {estrelas});
            """, ct);
        var avaliacao = await ObterAvaliacaoAsync(id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoTriagem.Sucesso, avaliacao);
    }

    public Task<ResumoAvaliacao> ResumoAvaliacoesAsync(int dias, CancellationToken ct)
    {
        var inicio = relogio.GetUtcNow().UtcDateTime.AddDays(-dias);
        return db.Database.SqlQuery<ResumoAvaliacao>($"""
            SELECT COUNT_BIG(*) AS Total, AVG(CAST(Estrelas AS decimal(6,2))) AS Media,
                COUNT_BIG(CASE WHEN Estrelas = 1 THEN 1 END) AS Uma,
                COUNT_BIG(CASE WHEN Estrelas = 2 THEN 1 END) AS Duas,
                COUNT_BIG(CASE WHEN Estrelas = 3 THEN 1 END) AS Tres,
                COUNT_BIG(CASE WHEN Estrelas = 4 THEN 1 END) AS Quatro,
                COUNT_BIG(CASE WHEN Estrelas = 5 THEN 1 END) AS Cinco
            FROM suporte.AvaliacoesChamado WHERE AvaliadoEm >= {inicio}
            """).SingleAsync(ct);
    }

    private IQueryable<ChamadoTriagem> Chamados() => db.Database.SqlQueryRaw<ChamadoTriagem>("""
        SELECT ChamadoId, NumeroProtocolo, UsuarioSolicitanteId, Assunto, DescricaoInicial, Status,
            TODATETIMEOFFSET(DataAtualizacao, '+00:00') AS DataAtualizacao, ResponsavelId, SemAtendente, VersaoAtribuicao
        FROM suporte.FilaAtendimento
        """);

    private Task<bool> BloquearChamadoAsync(Guid id, Guid? usuario, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM suporte.Chamados WITH (UPDLOCK,HOLDLOCK)
            WHERE ChamadoId = {id} AND ({usuario} IS NULL OR UsuarioSolicitanteId = {usuario})
            """).AnyAsync(ct);

    private Task<AvaliacaoSuporte?> ObterAvaliacaoAsync(Guid id, CancellationToken ct)
        => db.Database.SqlQuery<AvaliacaoSuporte>($"""
            SELECT Estrelas, TODATETIMEOFFSET(AvaliadoEm, '+00:00') AS AvaliadoEm
            FROM suporte.AvaliacoesChamado WHERE ChamadoId = {id}
            """).SingleOrDefaultAsync(ct);

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);

    private static bool PodeAvaliar(string status) => status is "RESOLVIDO" or "ENCERRADO";
}
