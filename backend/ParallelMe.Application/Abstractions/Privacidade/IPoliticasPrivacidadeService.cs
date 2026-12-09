using ParallelMe.Application.DTOs.Privacidade;

namespace ParallelMe.Application.Abstractions.Privacidade;

public interface IPoliticasPrivacidadeService
{
    Task<IReadOnlyList<PoliticaObrigatoriaResponse>>
        ObterObrigatoriasVigentesAsync(
            CancellationToken cancellationToken = default);
}