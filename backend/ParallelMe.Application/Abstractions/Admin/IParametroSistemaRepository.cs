using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public interface IParametroSistemaRepository
{
    Task<IReadOnlyList<ParametroSistemaLeitura>> ObterAsync(
        IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default);
}
