using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Suporte;

public sealed record VolumeDiaSuporte(DateOnly Dia, int Abertos, int Resolvidos, int Encerrados);
public sealed record DemandaHoraSuporte(int HoraUtc, int Abertos);
public sealed record DemandaOrigemSuporte(string Origem, int Abertos);
public sealed record AtividadeDiaSuporte(DateOnly Dia, int Usuarios, int RespostasPublicas, int NotasInternas);
public sealed record TempoDiaSuporte(DateOnly Dia, int Amostra, double MediaMinutos);
public sealed record ReaberturasCategoriaSuporte(short CategoriaId, int Chamados, int Eventos);
public sealed record SatisfacaoCategoriaSuporte(short CategoriaId, int Estrelas, int Total);
public sealed record CumprimentoCategoriaSuporte(short CategoriaId, int RespostasNoPrazo, int RespostasForaDoPrazo,
    int RespostasPendentes, int ResolucoesNoPrazo, int ResolucoesForaDoPrazo, int ResolucoesPendentes);
public sealed record IdadeFilaSuporte(string Status, int AteUmDia, int AteTresDias, int AteSeteDias, int MaisDeSeteDias);
public sealed record CargaAtendenteSuporte(Guid ResponsavelId, int Abertos, int EmAtendimento, int AguardandoUsuario);
public sealed record AtribuicoesDiaSuporte(DateOnly Dia, int Iniciais, int Transferencias, int Liberacoes);

public sealed class IndicadoresAtendimento(ParallelMeDbContext db)
{
    public Task<bool> PermitidoAsync(Guid operador, CancellationToken ct)
    {
        const string permissao = "SUPORTE.GERIR_FILA";
        return db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})")
            .AnyAsync(ct);
    }

    public Task<List<VolumeDiaSuporte>> VolumeAsync(DateTime de, DateTime ate, short? categoria, CancellationToken ct) =>
        db.Database.SqlQuery<VolumeDiaSuporte>($"""
            SELECT Dia, COUNT(CASE WHEN Evento = 1 THEN 1 END) AS Abertos,
                COUNT(CASE WHEN Evento = 2 THEN 1 END) AS Resolvidos, COUNT(CASE WHEN Evento = 3 THEN 1 END) AS Encerrados
            FROM (
                SELECT CONVERT(date, c.DataCriacao) AS Dia, 1 AS Evento
                FROM suporte.Chamados c WHERE c.DataCriacao >= {de} AND c.DataCriacao < {ate}
                    AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria})
                UNION ALL
                SELECT CONVERT(date, h.DataEvento), CASE s.Codigo WHEN 'RESOLVIDO' THEN 2 ELSE 3 END
                FROM suporte.HistoricoChamado h JOIN suporte.StatusChamado s ON s.StatusChamadoId = h.StatusNovoId
                JOIN suporte.Chamados c ON c.ChamadoId = h.ChamadoId
                WHERE h.DataEvento >= {de} AND h.DataEvento < {ate} AND s.Codigo IN ('RESOLVIDO','ENCERRADO')
                    AND (h.StatusAnteriorId IS NULL OR h.StatusAnteriorId <> h.StatusNovoId)
                    AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria})
            ) eventos GROUP BY Dia
            """).OrderBy(d => d.Dia).ToListAsync(ct);

    public Task<List<DemandaHoraSuporte>> DemandaHoraAsync(DateTime de, DateTime ate, short? categoria, CancellationToken ct) =>
        db.Database.SqlQuery<DemandaHoraSuporte>($"""
            SELECT DATEPART(hour, DataCriacao) AS HoraUtc, COUNT(*) AS Abertos
            FROM suporte.Chamados WHERE DataCriacao >= {de} AND DataCriacao < {ate}
                AND ({categoria} IS NULL OR CategoriaSuporteId = {categoria})
            GROUP BY DATEPART(hour, DataCriacao)
            """).OrderBy(d => d.HoraUtc).ToListAsync(ct);

    public Task<List<DemandaOrigemSuporte>> DemandaOrigemAsync(DateTime de, DateTime ate, short? categoria, CancellationToken ct) =>
        db.Database.SqlQuery<DemandaOrigemSuporte>($"""
            SELECT Origem, COUNT(*) AS Abertos FROM suporte.Chamados
            WHERE DataCriacao >= {de} AND DataCriacao < {ate}
                AND ({categoria} IS NULL OR CategoriaSuporteId = {categoria}) GROUP BY Origem
            """).OrderBy(d => d.Origem).ToListAsync(ct);

    public Task<List<AtividadeDiaSuporte>> MensagensAsync(DateTime de, DateTime ate, short? categoria, CancellationToken ct) =>
        db.Database.SqlQuery<AtividadeDiaSuporte>($"""
            SELECT CONVERT(date, m.DataCriacao) AS Dia,
                COUNT(CASE WHEN m.TipoAutor = 'USUARIO' THEN 1 END) AS Usuarios,
                COUNT(CASE WHEN m.TipoAutor = 'SUPORTE' AND m.NotaInterna = 0 THEN 1 END) AS RespostasPublicas,
                COUNT(CASE WHEN m.TipoAutor = 'SUPORTE' AND m.NotaInterna = 1 THEN 1 END) AS NotasInternas
            FROM suporte.MensagensChamado m JOIN suporte.Chamados c ON c.ChamadoId = m.ChamadoId
            WHERE m.DataCriacao >= {de} AND m.DataCriacao < {ate}
                AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria}) GROUP BY CONVERT(date, m.DataCriacao)
            """).OrderBy(d => d.Dia).ToListAsync(ct);

    public Task<List<TempoDiaSuporte>> TempoAsync(DateTime de, DateTime ate, short? categoria, bool resolucao, CancellationToken ct) =>
        db.Database.SqlQuery<TempoDiaSuporte>($"""
            SELECT CONVERT(date, p.DataCriacao) AS Dia, COUNT(*) AS Amostra,
                AVG(CONVERT(float, DATEDIFF_BIG(second, p.DataCriacao, evento.DataEvento)) / 60.0) AS MediaMinutos
            FROM suporte.PrazosChamados p
            CROSS APPLY (VALUES (CASE WHEN {resolucao} = 1 THEN p.ResolvidoEm ELSE p.RespondidoEm END)) evento(DataEvento)
            WHERE p.DataCriacao >= {de} AND p.DataCriacao < {ate} AND evento.DataEvento >= p.DataCriacao
                AND ({categoria} IS NULL OR p.CategoriaId = {categoria})
            GROUP BY CONVERT(date, p.DataCriacao)
            """).OrderBy(d => d.Dia).ToListAsync(ct);

    public Task<List<ReaberturasCategoriaSuporte>> ReaberturasAsync(DateTime de, DateTime ate, short? categoria, CancellationToken ct) =>
        db.Database.SqlQuery<ReaberturasCategoriaSuporte>($"""
            SELECT c.CategoriaSuporteId AS CategoriaId, COUNT(DISTINCT c.ChamadoId) AS Chamados, COUNT(*) AS Eventos
            FROM suporte.HistoricoChamado h JOIN suporte.Chamados c ON c.ChamadoId = h.ChamadoId
            LEFT JOIN suporte.StatusChamado anterior ON anterior.StatusChamadoId = h.StatusAnteriorId
            LEFT JOIN suporte.StatusChamado novo ON novo.StatusChamadoId = h.StatusNovoId
            WHERE h.DataEvento >= {de} AND h.DataEvento < {ate}
                AND (h.TipoEvento = 'REABERTURA' OR (anterior.Codigo = 'RESOLVIDO' AND novo.Codigo = 'EM_ATENDIMENTO'))
                AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria})
            GROUP BY c.CategoriaSuporteId
            """).OrderBy(c => c.CategoriaId).ToListAsync(ct);

    public Task<List<SatisfacaoCategoriaSuporte>> SatisfacaoAsync(DateTime de, DateTime ate, short? categoria,
        CancellationToken ct) =>
        db.Database.SqlQuery<SatisfacaoCategoriaSuporte>($"""
            SELECT c.CategoriaSuporteId AS CategoriaId, a.Estrelas, COUNT(*) AS Total
            FROM suporte.AvaliacoesChamado a JOIN suporte.Chamados c ON c.ChamadoId = a.ChamadoId
            WHERE a.AvaliadoEm >= {de} AND a.AvaliadoEm < {ate}
                AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria})
            GROUP BY c.CategoriaSuporteId, a.Estrelas
            """).OrderBy(c => c.CategoriaId).ThenBy(c => c.Estrelas).ToListAsync(ct);

    public Task<List<CumprimentoCategoriaSuporte>> CumprimentoAsync(DateTime de, DateTime ate, short? categoria,
        CancellationToken ct) =>
        db.Database.SqlQuery<CumprimentoCategoriaSuporte>($"""
            SELECT CategoriaId,
                COUNT(CASE WHEN RespondidoEm <= RespostaAte THEN 1 END) AS RespostasNoPrazo,
                COUNT(CASE WHEN COALESCE(RespondidoEm, SYSUTCDATETIME()) > RespostaAte THEN 1 END) AS RespostasForaDoPrazo,
                COUNT(CASE WHEN RespondidoEm IS NULL AND SYSUTCDATETIME() <= RespostaAte THEN 1 END) AS RespostasPendentes,
                COUNT(CASE WHEN ResolvidoEm <= ResolucaoAte THEN 1 END) AS ResolucoesNoPrazo,
                COUNT(CASE WHEN COALESCE(ResolvidoEm, SYSUTCDATETIME()) > ResolucaoAte THEN 1 END) AS ResolucoesForaDoPrazo,
                COUNT(CASE WHEN ResolvidoEm IS NULL AND SYSUTCDATETIME() <= ResolucaoAte THEN 1 END) AS ResolucoesPendentes
            FROM suporte.PrazosChamados WHERE DataCriacao >= {de} AND DataCriacao < {ate}
                AND RespostaAte IS NOT NULL AND ({categoria} IS NULL OR CategoriaId = {categoria})
            GROUP BY CategoriaId
            """).OrderBy(c => c.CategoriaId).ToListAsync(ct);

    public Task<List<IdadeFilaSuporte>> IdadeFilaAsync(short? categoria, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        return db.Database.SqlQuery<IdadeFilaSuporte>($"""
            SELECT s.Codigo AS Status, COUNT(CASE WHEN c.DataCriacao >= DATEADD(day, -1, {agora}) THEN 1 END) AS AteUmDia,
                COUNT(CASE WHEN c.DataCriacao >= DATEADD(day, -3, {agora}) AND c.DataCriacao < DATEADD(day, -1, {agora}) THEN 1 END) AS AteTresDias,
                COUNT(CASE WHEN c.DataCriacao >= DATEADD(day, -7, {agora}) AND c.DataCriacao < DATEADD(day, -3, {agora}) THEN 1 END) AS AteSeteDias,
                COUNT(CASE WHEN c.DataCriacao < DATEADD(day, -7, {agora}) THEN 1 END) AS MaisDeSeteDias
            FROM suporte.Chamados c JOIN suporte.StatusChamado s ON s.StatusChamadoId = c.StatusChamadoId
            WHERE s.Codigo IN ('ABERTO','EM_ATENDIMENTO','AGUARDANDO_USUARIO')
                AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria}) GROUP BY s.Codigo
            """).OrderBy(c => c.Status).ToListAsync(ct);
    }

    public Task<List<CargaAtendenteSuporte>> CargaAsync(short? categoria, int pagina, CancellationToken ct) =>
        db.Database.SqlQuery<CargaAtendenteSuporte>($"""
            SELECT f.ResponsavelId, COUNT(CASE WHEN f.Status = 'ABERTO' THEN 1 END) AS Abertos,
                COUNT(CASE WHEN f.Status = 'EM_ATENDIMENTO' THEN 1 END) AS EmAtendimento,
                COUNT(CASE WHEN f.Status = 'AGUARDANDO_USUARIO' THEN 1 END) AS AguardandoUsuario
            FROM suporte.FilaAtendimento f JOIN suporte.Chamados c ON c.ChamadoId = f.ChamadoId
            WHERE f.SemAtendente = 0 AND f.ResponsavelId IS NOT NULL
                AND f.Status IN ('ABERTO','EM_ATENDIMENTO','AGUARDANDO_USUARIO')
                AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria}) GROUP BY f.ResponsavelId
            """).OrderByDescending(c => c.Abertos + c.EmAtendimento + c.AguardandoUsuario).ThenBy(c => c.ResponsavelId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<AtribuicoesDiaSuporte>> AtribuicoesAsync(DateTime de, DateTime ate, short? categoria, CancellationToken ct) =>
        db.Database.SqlQuery<AtribuicoesDiaSuporte>($"""
            SELECT CONVERT(date, a.DataEvento) AS Dia,
                COUNT(CASE WHEN a.ResponsavelAnteriorId IS NULL THEN 1 END) AS Iniciais,
                COUNT(CASE WHEN a.ResponsavelAnteriorId IS NOT NULL AND a.ResponsavelId IS NOT NULL THEN 1 END) AS Transferencias,
                COUNT(CASE WHEN a.ResponsavelId IS NULL THEN 1 END) AS Liberacoes
            FROM suporte.AtribuicoesChamado a JOIN suporte.Chamados c ON c.ChamadoId = a.ChamadoId
            WHERE a.DataEvento >= {de} AND a.DataEvento < {ate}
                AND ({categoria} IS NULL OR c.CategoriaSuporteId = {categoria}) GROUP BY CONVERT(date, a.DataEvento)
            """).OrderBy(c => c.Dia).ToListAsync(ct);
}
