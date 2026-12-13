using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed partial class ConsultaAcessoAdministrativo
{
    public async Task<(bool Autorizado, IReadOnlyList<PermissaoAdministrativa>? Permissoes)> PermissoesDoAdministradorAsync(
        Guid usuario, Guid administradorId, CancellationToken ct)
    {
        var permitido = Permitido(usuario, "SISTEMA.CONSULTAR_ADMINISTRADORES")
            .Where(_ => Permitido(usuario, "SISTEMA.CONSULTAR_PERMISSOES").Any());
        if (!await permitido.AnyAsync(ct))
            return (false, null);

        var administrador = db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM admin.Administradores WHERE AdministradorId = {administradorId}
            """);
        if (!await administrador.AnyAsync(ct))
            return (true, null);

        var itens = await db.Database.SqlQuery<PermissaoAdministrativa>($"""
            SELECT p.Codigo, p.Nome, p.Modulo
            FROM admin.Administradores a CROSS JOIN admin.Permissoes p
            CROSS APPLY admin.PermissaoAtiva(a.UsuarioId, p.Codigo) concessao
            WHERE a.AdministradorId = {administradorId}
            """).Where(p => permitido.Any()).OrderBy(p => p.Modulo).ThenBy(p => p.Codigo).ToListAsync(ct);
        return (true, itens);
    }

    public async Task<IReadOnlyList<ContagemPainelAdministrativo>?> ResumirCatalogoPorModuloAsync(Guid usuario,
        CancellationToken ct)
    {
        var permitido = Permitido(usuario, "SISTEMA.CONSULTAR_PERMISSOES");
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQueryRaw<ContagemPainelAdministrativo>("""
            SELECT Modulo AS Chave, COUNT_BIG(*) AS Total FROM admin.Permissoes WHERE Ativa = 1 GROUP BY Modulo
            """).Where(c => permitido.Any()).OrderBy(c => c.Chave).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ContagemPainelAdministrativo>?> ResumirAuditoriaAsync(Guid usuario, bool agruparPorAcao,
        string? modulo, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct)
    {
        var permitido = Permitido(usuario, "SISTEMA.CONSULTAR_AUDITORIA");
        if (!await permitido.AnyAsync(ct))
            return null;

        return await EventosAuditoria(modulo, null, de, ate).Where(e => permitido.Any())
            .GroupBy(e => agruparPorAcao ? e.Acao : e.Modulo)
            .Select(g => new { Chave = g.Key, Total = g.LongCount() })
            .OrderByDescending(c => c.Total).ThenBy(c => c.Chave)
            .Skip((pagina - 1) * PaginaPainel).Take(PaginaPainel)
            .Select(c => new ContagemPainelAdministrativo(c.Chave, c.Total)).ToListAsync(ct);
    }
}
