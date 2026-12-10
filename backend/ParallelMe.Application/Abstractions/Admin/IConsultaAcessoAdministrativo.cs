using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public interface IConsultaAcessoAdministrativo
{
    Task<IReadOnlyList<PermissaoAdministrativa>?> ListarPermissoesAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<PerfilAdministrativo>?> ListarPerfisAsync(Guid usuario, bool incluirInativos, int pagina, CancellationToken ct);
    Task<IReadOnlyList<PermissaoCatalogoAdministrativo>?> ListarCatalogoAsync(Guid usuario, string? modulo,
        bool incluirInativas, int pagina, CancellationToken ct);
    Task<IReadOnlyList<AdministradorCatalogo>?> ListarAdministradoresAsync(Guid usuario, bool incluirInativos,
        int pagina, CancellationToken ct);
    Task<IReadOnlyList<EventoAuditoriaAdministrativa>?> ListarAuditoriaAsync(Guid usuario, string? modulo,
        Guid? operador, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct);
}
