using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed partial class ConsultaAcessoAdministrativo(ParallelMeDbContext db) : IConsultaAcessoAdministrativo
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

    private sealed record Perfil(Guid PerfilId, string Codigo, string Nome, string? Descricao, bool Sistema, bool Ativo,
        string? CodigoPermissao, string? NomePermissao, string? ModuloPermissao, bool? PermissaoAtiva);

    public async Task<IReadOnlyList<PerfilAdministrativo>?> ListarPerfisAsync(Guid usuario, bool incluirInativos,
        int pagina, CancellationToken ct, Guid? perfilId = null, Guid? permissaoId = null)
    {
        const string codigo = "SISTEMA.CONSULTAR_PERFIS";
        const int tamanho = 30;
        var permitido = Permitido(usuario, codigo);
        if (permissaoId.HasValue)
            permitido = permitido.Where(_ => Permitido(usuario, "SISTEMA.CONSULTAR_PERMISSOES").Any());
        if (!await permitido.AnyAsync(ct))
            return null;

        var linhas = await db.Database.SqlQuery<Perfil>($"""
            SELECT perfil.PerfilAcessoId AS PerfilId, perfil.Codigo, perfil.Nome, perfil.Descricao, perfil.Sistema, perfil.Ativo,
                p.Codigo AS CodigoPermissao, p.Nome AS NomePermissao, p.Modulo AS ModuloPermissao, p.Ativa AS PermissaoAtiva
            FROM (
                SELECT PerfilAcessoId, Codigo, Nome, Descricao, Sistema, Ativo FROM admin.PerfisAcesso
                WHERE (Ativo = 1 OR {incluirInativos} = 1)
                    AND ({perfilId} IS NULL OR PerfilAcessoId = {perfilId})
                    AND ({permissaoId} IS NULL OR EXISTS (
                        SELECT 1 FROM admin.PerfilPermissoes pp
                        WHERE pp.PerfilAcessoId = PerfisAcesso.PerfilAcessoId AND pp.PermissaoId = {permissaoId}))
                ORDER BY Nome, PerfilAcessoId OFFSET {(pagina - 1) * tamanho} ROWS FETCH NEXT {tamanho} ROWS ONLY
            ) perfil
            LEFT JOIN admin.PerfilPermissoes pp ON pp.PerfilAcessoId = perfil.PerfilAcessoId
            LEFT JOIN admin.Permissoes p ON p.PermissaoId = pp.PermissaoId
            """).Where(p => permitido.Any()).OrderBy(p => p.Nome).ThenBy(p => p.PerfilId)
            .ThenBy(p => p.ModuloPermissao).ThenBy(p => p.CodigoPermissao).ToListAsync(ct);

        return linhas.GroupBy(p => new { p.PerfilId, p.Codigo, p.Nome, p.Descricao, p.Sistema, p.Ativo })
            .Select(g => new PerfilAdministrativo(g.Key.PerfilId, g.Key.Codigo, g.Key.Nome, g.Key.Descricao,
                g.Key.Sistema, g.Key.Ativo, g.Where(p => p.CodigoPermissao is not null)
                    .Select(p => new PermissaoDoPerfil(p.CodigoPermissao!, p.NomePermissao!, p.ModuloPermissao!,
                        p.PermissaoAtiva == true)).ToArray())).ToArray();
    }
}
