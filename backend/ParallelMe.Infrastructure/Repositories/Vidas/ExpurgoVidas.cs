using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed record VidaNaFilaExpurgo(Guid VidaId, Guid SolicitanteId, DateTimeOffset SolicitadoEm, DateTimeOffset Prazo, string Estado);
public sealed record ComprovanteExpurgoVida(Guid VidaId, DateTimeOffset Prazo, DateTimeOffset ConcluidoEm,
    int Historias, int Memorias, int Conversas, int Arquivos, int ObjetosPendentes);
public sealed record ExpurgoVidaAdministrativo(Guid VidaId, Guid SolicitanteId, Guid? OperadorId,
    DateTimeOffset Prazo, DateTimeOffset ConcluidoEm, int Historias, int Memorias, int Conversas, int Arquivos, int ObjetosPendentes);
public sealed record ResumoExpurgoVidas(int EmRecuperacao, int Aptos, int Impedidos, int ComObjetosPendentes);

public sealed class ExpurgoVidas(ParallelMeDbContext db)
{
    private const string Consultar = "PRIVACIDADE.CONSULTAR_EXPURGOS_VIDAS";

    public Task<bool> PodeConsultarAsync(Guid operador, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {Consultar})
            """).AnyAsync(ct);

    public Task<List<VidaNaFilaExpurgo>> FilaAsync(string? estado, int pagina, CancellationToken ct)
        => Fila().Where(v => estado == null || v.Estado == estado).OrderBy(v => v.Prazo).ThenBy(v => v.VidaId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<List<VidaNaFilaExpurgo>> ImpedimentosAsync(int pagina, CancellationToken ct)
        => Fila().Where(v => v.Estado != "EM_RECUPERACAO" && v.Estado != "APTO").OrderBy(v => v.Prazo).ThenBy(v => v.VidaId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<VidaNaFilaExpurgo?> PendenteAsync(Guid vida, Guid? solicitante, CancellationToken ct)
        => Fila().SingleOrDefaultAsync(v => v.VidaId == vida && (solicitante == null || v.SolicitanteId == solicitante), ct);

    public Task<List<ComprovanteExpurgoVida>> ComprovantesAsync(Guid usuario, int pagina, CancellationToken ct)
        => Registros().Where(r => r.SolicitanteId == usuario).OrderByDescending(c => c.ConcluidoEm).ThenBy(c => c.VidaId)
            .Skip((pagina - 1) * 30).Take(30).Select(ProjecaoComprovante).ToListAsync(ct);

    public Task<ComprovanteExpurgoVida?> ComprovanteAsync(Guid usuario, Guid vida, CancellationToken ct)
        => Registros().Where(r => r.SolicitanteId == usuario && r.VidaId == vida)
            .Select(ProjecaoComprovante).SingleOrDefaultAsync(ct);

    public Task<List<ExpurgoVidaAdministrativo>> RegistrosAsync(int pagina, CancellationToken ct)
        => Registros().OrderByDescending(c => c.ConcluidoEm).ThenBy(c => c.VidaId)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<ExpurgoVidaAdministrativo?> RegistroAsync(Guid vida, CancellationToken ct)
        => Registros().SingleOrDefaultAsync(c => c.VidaId == vida, ct);

    public Task<ResumoExpurgoVidas> ResumoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<ResumoExpurgoVidas>("""
            SELECT COUNT(CASE WHEN Estado = 'EM_RECUPERACAO' THEN 1 END) AS EmRecuperacao,
                COUNT(CASE WHEN Estado = 'APTO' THEN 1 END) AS Aptos,
                COUNT(CASE WHEN Estado NOT IN ('EM_RECUPERACAO','APTO') THEN 1 END) AS Impedidos,
                (SELECT COUNT(DISTINCT o.VidaId) FROM vidas.ExpurgosVidaObjetos o
                    JOIN armazenamento.ExclusoesNuvem n ON n.ChaveNuvem = o.ChaveNuvem) AS ComObjetosPendentes
            FROM vidas.FilaExpurgosVida
            """).SingleAsync(ct);

    public async Task<string> ProcessarAsync(Guid vida, Guid? operador, CancellationToken ct)
    {
        var resultado = await db.Database.SqlQuery<string>($"""
            EXEC vidas.usp_ExpurgarVida @VidaId={vida}, @OperadorId={operador}
            """).ToListAsync(ct);
        return resultado.Single();
    }

    private IQueryable<VidaNaFilaExpurgo> Fila() => db.Database.SqlQueryRaw<VidaNaFilaExpurgo>("""
        SELECT VidaId, SolicitanteId, TODATETIMEOFFSET(SolicitadoEm, '+00:00') AS SolicitadoEm,
            TODATETIMEOFFSET(Prazo, '+00:00') AS Prazo, Estado FROM vidas.FilaExpurgosVida
        """);

    private static readonly System.Linq.Expressions.Expression<Func<ExpurgoVidaAdministrativo, ComprovanteExpurgoVida>>
        ProjecaoComprovante = r => new(r.VidaId, r.Prazo, r.ConcluidoEm,
            r.Historias, r.Memorias, r.Conversas, r.Arquivos, r.ObjetosPendentes);

    private IQueryable<ExpurgoVidaAdministrativo> Registros() => db.Database.SqlQueryRaw<ExpurgoVidaAdministrativo>("""
        SELECT e.VidaId, e.SolicitanteId, e.OperadorId, TODATETIMEOFFSET(e.Prazo, '+00:00') AS Prazo,
            TODATETIMEOFFSET(e.ConcluidoEm, '+00:00') AS ConcluidoEm, e.Historias, e.Memorias, e.Conversas, e.Arquivos,
            (SELECT COUNT(*) FROM vidas.ExpurgosVidaObjetos o JOIN armazenamento.ExclusoesNuvem n
                ON n.ChaveNuvem = o.ChaveNuvem WHERE o.VidaId = e.VidaId) AS ObjetosPendentes
        FROM vidas.ExpurgosVida e
        """);
}
