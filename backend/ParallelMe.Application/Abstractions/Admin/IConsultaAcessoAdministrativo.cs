using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public interface IConsultaAcessoAdministrativo
{
    Task<IReadOnlyList<PermissaoAdministrativa>?> ListarPermissoesAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<PerfilAdministrativo>?> ListarPerfisAsync(Guid usuario, bool incluirInativos, int pagina, CancellationToken ct);
}
