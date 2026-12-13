using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public interface IConsultaAcessoAdministrativo
{
    Task<IReadOnlyList<PermissaoAdministrativa>?> ListarPermissoesAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<PerfilAdministrativo>?> ListarPerfisAsync(Guid usuario, bool incluirInativos, int pagina, CancellationToken ct,
        Guid? perfilId = null, Guid? permissaoId = null);
    Task<IReadOnlyList<PermissaoCatalogoAdministrativo>?> ListarCatalogoAsync(Guid usuario, string? modulo,
        bool incluirInativas, int pagina, CancellationToken ct, Guid? permissaoId = null);
    Task<IReadOnlyList<AdministradorCatalogo>?> ListarAdministradoresAsync(Guid usuario, bool incluirInativos,
        int pagina, CancellationToken ct, Guid? administradorId = null, Guid? perfilId = null);
    Task<IReadOnlyList<EventoAuditoriaAdministrativa>?> ListarAuditoriaAsync(Guid usuario, string? modulo,
        Guid? operador, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct, long? eventoId = null);
    Task<(bool Autorizado, IReadOnlyList<PermissaoAdministrativa>? Permissoes)> PermissoesDoAdministradorAsync(
        Guid usuario, Guid administradorId, CancellationToken ct);
    Task<IReadOnlyList<ContagemPainelAdministrativo>?> ResumirCatalogoPorModuloAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<ContagemPainelAdministrativo>?> ResumirAuditoriaAsync(Guid usuario, bool agruparPorAcao,
        string? modulo, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct);
}
