using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public interface IParametroSistemaService
{
    Task<ParametrosSistema> ObterObrigatoriosAsync(
        IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default);
}
