using System.Data;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public sealed record PreferenciaCanal(string Tipo, string Nome, string Categoria, string NomeCategoria, short OrdemExibicao,
    string? Descricao, bool Disponivel, bool Obrigatorio, bool? Preferencia, bool Efetiva);
public sealed record CategoriaCanal(string Codigo, string Nome, int Tipos, int Efetivas, int Obrigatorias);
public sealed record ResumoCanal(int Tipos, int Efetivas, int Obrigatorias, int Personalizadas, int Indisponiveis);
public sealed record EventoPreferenciaCanal(long EventoId, string Tipo, bool? Anterior, bool? Atual, DateTimeOffset AlteradoEm);
public sealed record AlteracaoPreferenciaCanal(int Resultado, int Alteradas);

public sealed class PreferenciasCanais(ParallelMeDbContext db)
{
    private const int TamanhoPagina = 30;

    public Task<List<PreferenciaCanal>> TiposAsync(Guid usuario, string canal, string? categoria,
        bool? efetiva, int pagina, CancellationToken ct)
        => Preferencias(usuario, canal).Where(p => (categoria == null || p.Categoria == categoria) &&
            (!efetiva.HasValue || p.Efetiva == efetiva))
            .OrderBy(p => p.OrdemExibicao).ThenBy(p => p.Tipo)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<PreferenciaCanal?> TipoAsync(Guid usuario, string canal, string tipo, CancellationToken ct)
        => Preferencias(usuario, canal).SingleOrDefaultAsync(p => p.Tipo == tipo, ct);

    public Task<List<CategoriaCanal>> CategoriasAsync(Guid usuario, string canal, int pagina, CancellationToken ct)
        => Categorias(usuario, canal).OrderBy(c => c.Codigo).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<CategoriaCanal?> CategoriaAsync(Guid usuario, string canal, string categoria, CancellationToken ct)
        => Categorias(usuario, canal).SingleOrDefaultAsync(c => c.Codigo == categoria, ct);

    public Task<ResumoCanal> ResumoAsync(Guid usuario, string canal, CancellationToken ct)
        => db.Database.SqlQuery<ResumoCanal>($"""
            SELECT COUNT(*) AS Tipos, COUNT(CASE WHEN Efetiva = 1 THEN 1 END) AS Efetivas,
                COUNT(CASE WHEN Obrigatorio = 1 THEN 1 END) AS Obrigatorias,
                COUNT(CASE WHEN Preferencia IS NOT NULL THEN 1 END) AS Personalizadas,
                COUNT(CASE WHEN Disponivel = 0 THEN 1 END) AS Indisponiveis
            FROM notificacoes.PreferenciasCanal({usuario}, {canal})
            """).SingleAsync(ct);

    public Task<List<EventoPreferenciaCanal>> HistoricoAsync(Guid usuario, string canal, string? tipo, int pagina, CancellationToken ct)
        => db.Database.SqlQuery<EventoPreferenciaCanal>($"""
            SELECT h.EventoId, t.Codigo AS Tipo, h.Anterior, h.Atual, TODATETIMEOFFSET(h.AlteradoEm, '+00:00') AS AlteradoEm
            FROM notificacoes.HistoricoPreferenciasUsuario h
            JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = h.TipoNotificacaoId
            JOIN notificacoes.Canais c ON c.CanalNotificacaoId = h.CanalNotificacaoId
            WHERE h.UsuarioId = {usuario} AND c.Codigo = {canal} AND ({tipo} IS NULL OR t.Codigo = {tipo})
            """).OrderByDescending(e => e.EventoId).Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<AlteracaoPreferenciaCanal> AlterarAsync(Guid usuario, string canal, string? tipo, string? categoria,
        bool? habilitada, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var resultado = await db.Database.SqlQuery<AlteracaoPreferenciaCanal>($"""
            EXEC notificacoes.usp_AlterarPreferenciasCanal @Usuario = {usuario}, @Canal = {canal},
                @Tipo = {tipo}, @Categoria = {categoria}, @Habilitada = {habilitada}
            """).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return resultado.Single();
    }

    private IQueryable<PreferenciaCanal> Preferencias(Guid usuario, string canal)
        => db.Database.SqlQuery<PreferenciaCanal>($"""
            SELECT Tipo, Nome, Categoria, NomeCategoria, OrdemExibicao, Descricao, Disponivel, Obrigatorio, Preferencia, Efetiva
            FROM notificacoes.PreferenciasCanal({usuario}, {canal})
            """);

    private IQueryable<CategoriaCanal> Categorias(Guid usuario, string canal)
        => db.Database.SqlQuery<CategoriaCanal>($"""
            SELECT Categoria AS Codigo, NomeCategoria AS Nome, COUNT(*) AS Tipos,
                COUNT(CASE WHEN Efetiva = 1 THEN 1 END) AS Efetivas,
                COUNT(CASE WHEN Obrigatorio = 1 THEN 1 END) AS Obrigatorias
            FROM notificacoes.PreferenciasCanal({usuario}, {canal}) GROUP BY Categoria, NomeCategoria
            """);
}
