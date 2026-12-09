using ParallelMe.Domain.Entities.Privacidade;

namespace ParallelMe.Application.Abstractions.Privacidade;

public interface IPoliticaPrivacidadeRepository
{
    Task<IReadOnlyList<PoliticaPrivacidade>>
        ObterObrigatoriasVigentesAsync(
            DateTime dataReferenciaUtc,
            CancellationToken cancellationToken = default);

    Task AdicionarAceiteAsync(
        AceitePolitica aceite,
        CancellationToken cancellationToken = default);
}