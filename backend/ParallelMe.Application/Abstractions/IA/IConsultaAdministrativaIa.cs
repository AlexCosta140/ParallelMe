using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IConsultaAdministrativaIa
{
    Task<IReadOnlyList<ConfiguracaoIaAdministrativa>?> ListarAsync(Guid operador, string? plano, CancellationToken ct);
}
