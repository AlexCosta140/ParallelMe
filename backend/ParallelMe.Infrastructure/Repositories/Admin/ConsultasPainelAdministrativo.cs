using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed partial class ConsultaAcessoAdministrativo
{
    private const int PaginaPainel = 30;
    private sealed record AdministradorLinha(Guid AdministradorId, Guid UsuarioId, string? Nome, bool Ativo,
        DateTime DataConcessao, DateTime? DataRevogacao, Guid? PerfilId, string? PerfilCodigo, string? PerfilNome, bool? PerfilAtivo);

    private IQueryable<int> Permitido(Guid usuario, string codigo) => db.Database.SqlQuery<int>($"""
        SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({usuario}, {codigo})
        """);

    public async Task<IReadOnlyList<PermissaoCatalogoAdministrativo>?> ListarCatalogoAsync(Guid usuario, string? modulo,
        bool incluirInativas, int pagina, CancellationToken ct, Guid? permissaoId = null)
    {
        var permitido = Permitido(usuario, "SISTEMA.CONSULTAR_PERMISSOES");
        if (!await permitido.AnyAsync(ct))
            return null;

        return await db.Database.SqlQuery<PermissaoCatalogoAdministrativo>($"""
            SELECT PermissaoId, Codigo, Nome, Modulo, Descricao, Ativa FROM admin.Permissoes
            WHERE ({modulo} IS NULL OR Modulo = {modulo}) AND (Ativa = 1 OR {incluirInativas} = 1)
                AND ({permissaoId} IS NULL OR PermissaoId = {permissaoId})
            """).Where(p => permitido.Any()).OrderBy(p => p.Modulo).ThenBy(p => p.Codigo)
            .Skip((pagina - 1) * PaginaPainel).Take(PaginaPainel).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AdministradorCatalogo>?> ListarAdministradoresAsync(Guid usuario, bool incluirInativos,
        int pagina, CancellationToken ct, Guid? administradorId = null, Guid? perfilId = null)
    {
        var permitido = Permitido(usuario, "SISTEMA.CONSULTAR_ADMINISTRADORES");
        if (perfilId.HasValue)
            permitido = permitido.Where(_ => Permitido(usuario, "SISTEMA.CONSULTAR_PERFIS").Any());
        if (!await permitido.AnyAsync(ct))
            return null;

        var linhas = await db.Database.SqlQuery<AdministradorLinha>($"""
            SELECT a.AdministradorId, a.UsuarioId,
                CASE WHEN u.UsuarioId IS NOT NULL THEN CONCAT(u.Nome, N' ', u.Sobrenome) END AS Nome,
                CAST(CASE WHEN a.Ativo = 1 AND a.DataRevogacao IS NULL THEN 1 ELSE 0 END AS bit) AS Ativo,
                a.DataConcessao, a.DataRevogacao, p.PerfilAcessoId AS PerfilId, p.Codigo AS PerfilCodigo,
                p.Nome AS PerfilNome, p.Ativo AS PerfilAtivo
            FROM (
                SELECT AdministradorId, UsuarioId, Ativo, DataConcessao, DataRevogacao FROM admin.Administradores
                WHERE ((Ativo = 1 AND DataRevogacao IS NULL) OR {incluirInativos} = 1)
                    AND ({administradorId} IS NULL OR AdministradorId = {administradorId})
                    AND ({perfilId} IS NULL OR EXISTS (
                        SELECT 1 FROM admin.AdministradorPerfis ap
                        WHERE ap.AdministradorId = Administradores.AdministradorId AND ap.PerfilAcessoId = {perfilId}))
                ORDER BY DataConcessao DESC, AdministradorId
                OFFSET {(pagina - 1) * PaginaPainel} ROWS FETCH NEXT {PaginaPainel} ROWS ONLY
            ) a
            LEFT JOIN usuarios.Usuarios u ON u.UsuarioId = a.UsuarioId
            LEFT JOIN admin.AdministradorPerfis ap ON ap.AdministradorId = a.AdministradorId
            LEFT JOIN admin.PerfisAcesso p ON p.PerfilAcessoId = ap.PerfilAcessoId
            """).Where(a => permitido.Any()).OrderByDescending(a => a.DataConcessao).ThenBy(a => a.AdministradorId)
            .ThenBy(a => a.PerfilCodigo).ToListAsync(ct);

        return linhas.GroupBy(a => new { a.AdministradorId, a.UsuarioId, a.Nome, a.Ativo, a.DataConcessao, a.DataRevogacao })
            .Select(g => new AdministradorCatalogo(g.Key.AdministradorId, g.Key.UsuarioId, g.Key.Nome, g.Key.Ativo,
                g.Key.DataConcessao, g.Key.DataRevogacao, g.Where(p => p.PerfilId.HasValue)
                    .Select(p => new PerfilDoAdministrador(p.PerfilId!.Value, p.PerfilCodigo!, p.PerfilNome!,
                        p.PerfilAtivo == true)).ToArray())).ToArray();
    }

    public async Task<IReadOnlyList<EventoAuditoriaAdministrativa>?> ListarAuditoriaAsync(Guid usuario, string? modulo,
        Guid? operador, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct, long? eventoId = null)
    {
        var permitido = Permitido(usuario, "SISTEMA.CONSULTAR_AUDITORIA");
        if (!await permitido.AnyAsync(ct))
            return null;

        return await EventosAuditoria(modulo, operador, de, ate, eventoId)
            .Where(a => permitido.Any()).OrderByDescending(a => a.DataEvento).ThenByDescending(a => a.EventoId)
            .Skip((pagina - 1) * PaginaPainel).Take(PaginaPainel).ToListAsync(ct);
    }

    private IQueryable<EventoAuditoriaAdministrativa> EventosAuditoria(string? modulo, Guid? operador,
        DateOnly? de, DateOnly? ate, long? eventoId = null)
    {
        var inicio = de?.ToDateTime(TimeOnly.MinValue);
        DateTime? fim = ate is DateOnly data && data < DateOnly.MaxValue
            ? data.AddDays(1).ToDateTime(TimeOnly.MinValue) : null;
        return db.Database.SqlQuery<EventoAuditoriaAdministrativa>($"""
            SELECT AuditoriaAdministrativaId AS EventoId, AdministradorUsuarioId AS OperadorUsuarioId,
                Acao, Modulo, Entidade, EntidadeId, DataEvento
            FROM admin.AuditoriaAdministrativa
            WHERE ({modulo} IS NULL OR Modulo = {modulo})
                AND ({operador} IS NULL OR AdministradorUsuarioId = {operador})
                AND ({eventoId} IS NULL OR AuditoriaAdministrativaId = {eventoId})
                AND ({inicio} IS NULL OR DataEvento >= {inicio}) AND ({fim} IS NULL OR DataEvento < {fim})
            """);
    }
}
