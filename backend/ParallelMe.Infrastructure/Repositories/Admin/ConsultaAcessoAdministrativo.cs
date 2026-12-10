using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class ConsultaAcessoAdministrativo(ParallelMeDbContext db) : IConsultaAcessoAdministrativo
{
    private sealed record Permissao(string? Codigo, string? Nome, string? Modulo);

    public async Task<IReadOnlyList<PermissaoAdministrativa>?> ListarPermissoesAsync(Guid usuario, CancellationToken ct)
    {
        var linhas = await db.Database.SqlQuery<Permissao>($"""
            SELECT permissao.Codigo, permissao.Nome, permissao.Modulo
            FROM admin.Administradores a
            OUTER APPLY (
                SELECT p.Codigo, p.Nome, p.Modulo
                FROM admin.Permissoes p
                CROSS APPLY admin.PermissaoAtiva(a.UsuarioId, p.Codigo) autorizacao
            ) permissao
            WHERE a.UsuarioId = {usuario} AND a.Ativo = 1 AND a.DataRevogacao IS NULL
            """).OrderBy(p => p.Modulo).ThenBy(p => p.Codigo).ToListAsync(ct);

        if (linhas.Count == 0)
            return null;

        return linhas.Where(p => p.Codigo is not null)
            .Select(p => new PermissaoAdministrativa(p.Codigo!, p.Nome!, p.Modulo!)).ToArray();
    }
}
