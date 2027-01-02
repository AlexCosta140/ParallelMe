using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Services.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class PesquisaHistoricoVida(ParallelMeDbContext db)
{
    private const int TamanhoPagina = 12;

    public async Task<PaginaPesquisaHistoricoVida?> BuscarAsync(Guid usuario, Guid vida,
        ConsultaPesquisaVida consulta, int pagina, CancellationToken ct)
    {
        var acesso = new SegurancaVida(db).VidasAcessiveis(usuario, vida);
        if (!await acesso.AnyAsync(ct))
            return null;

        var resultados = await Classificar(usuario, vida, consulta)
            .Where(_ => acesso.Any())
            .OrderByDescending(r => r.Grupos)
            .ThenByDescending(r => r.Pontos)
            .ThenByDescending(r => r.DataReferencia)
            .ThenBy(r => r.Tipo)
            .ThenBy(r => r.Id)
            .Skip((pagina - 1) * TamanhoPagina)
            .Take(TamanhoPagina + 1)
            .ToListAsync(ct);

        var temMais = resultados.Count > TamanhoPagina;
        return new(consulta.Tipo, consulta.De, consulta.Ate,
            consulta.Termos.Select(t => t.Grupo).Distinct().Count(), pagina, temMais,
            resultados.Take(TamanhoPagina)
                .Select(r => new FontePesquisaHistoricoVida(r.Id, r.Tipo, r.Titulo, r.DataReferencia, r.Trecho, r.Grupos))
                .ToArray());
    }

    private IQueryable<ResultadoPesquisaHistoricoVida> Classificar(Guid usuario, Guid vida, ConsultaPesquisaVida consulta)
    {
        var termos = JsonSerializer.Serialize(consulta.Termos);
        var inicio = consulta.De?.ToDateTime(TimeOnly.MinValue);
        var fim = consulta.Ate?.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return db.Database.SqlQuery<ResultadoPesquisaHistoricoVida>($"""
            SELECT registro.Id, registro.Tipo, registro.Titulo, registro.DataReferencia,
                   ranking.Grupos, ranking.Pontos,
                   CONCAT(
                       CASE WHEN recorte.Inicio > 1 THEN N'… ' ELSE N'' END,
                       TRIM(SUBSTRING(registro.Conteudo COLLATE Latin1_General_100_CI_AI_SC, recorte.Inicio, 320)),
                       CASE WHEN LEN(registro.Conteudo COLLATE Latin1_General_100_CI_AI_SC) >= recorte.Inicio + 320 THEN N' …' ELSE N'' END
                   ) AS Trecho
            FROM (
                SELECT h.HistoriaId AS Id, 'historia' AS Tipo, h.Titulo, h.Conteudo,
                    COALESCE(CONVERT(datetime2(3), h.DataAcontecimento), h.DataCriacao) AS DataReferencia
                FROM vidas.Historias AS h
                WHERE h.VidaId = {vida} AND h.StatusHistoria = 1
                    AND (h.Visibilidade = 1 OR h.CriadoPorUsuarioId = {usuario})
                    AND ({consulta.Tipo} IS NULL OR {consulta.Tipo} = 'historia')
                UNION ALL
                SELECT m.MemoriaId, 'memoria', m.Titulo, m.Conteudo, m.DataCriacao
                FROM memorias.Memorias AS m
                WHERE m.VidaId = {vida} AND m.StatusMemoria = 1
                    AND (m.Visibilidade = 1 OR m.CriadoPorUsuarioId = {usuario})
                    AND ({consulta.Tipo} IS NULL OR {consulta.Tipo} = 'memoria')
            ) AS registro
            CROSS APPLY (VALUES (
                CONCAT(N' ', registro.Titulo, N' ') COLLATE Latin1_General_100_CI_AI_SC,
                CONCAT(N' ', registro.Conteudo, N' ') COLLATE Latin1_General_100_CI_AI_SC
            )) AS texto(Titulo, Conteudo)
            CROSS APPLY (
                SELECT COUNT(*) AS Grupos, COALESCE(SUM(encontrados.Peso), 0) AS Pontos,
                    MIN(encontrados.Posicao) AS Posicao
                FROM (
                    SELECT t.Grupo, MAX(relevancia.Peso) AS Peso, MIN(relevancia.Posicao) AS Posicao
                    FROM OPENJSON({termos}) WITH (Grupo int, Padrao nvarchar(300), Peso int) AS t
                    CROSS APPLY (VALUES (PATINDEX(t.Padrao, texto.Titulo), PATINDEX(t.Padrao, texto.Conteudo)))
                        AS posicao(Titulo, Conteudo)
                    CROSS APPLY (VALUES (
                        t.Peso + CASE WHEN posicao.Titulo > 0 THEN 5 ELSE 0 END,
                        NULLIF(posicao.Conteudo, 0)
                    )) AS relevancia(Peso, Posicao)
                    WHERE posicao.Titulo > 0 OR posicao.Conteudo > 0
                    GROUP BY t.Grupo
                ) AS encontrados
            ) AS ranking
            CROSS APPLY (VALUES (CASE WHEN ranking.Posicao > 65 THEN ranking.Posicao - 65 ELSE 1 END))
                AS recorte(Inicio)
            WHERE ranking.Grupos >= {consulta.MinimoGrupos}
                AND ({inicio} IS NULL OR registro.DataReferencia >= {inicio})
                AND ({fim} IS NULL OR registro.DataReferencia < {fim})
            """);
    }

    private sealed record ResultadoPesquisaHistoricoVida(Guid Id, string Tipo, string Titulo,
        DateTime DataReferencia, string Trecho, int Grupos, int Pontos);
}

public sealed record FontePesquisaHistoricoVida(Guid Id, string Tipo, string Titulo, DateTime DataReferencia,
    string Trecho, int Grupos);

public sealed record PaginaPesquisaHistoricoVida(string? Tipo, DateOnly? De, DateOnly? Ate, int TotalGrupos,
    int Pagina, bool TemMais, IReadOnlyList<FontePesquisaHistoricoVida> Fontes);
