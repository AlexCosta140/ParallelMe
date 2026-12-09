using ParallelMe.Application.DTOs.Seguranca;

namespace ParallelMe.Application.Abstractions.Seguranca;

public interface IAlteracaoSenhaRepository
{
    Task<bool> AplicarComRevogacaoAsync(
        Guid sessaoId, AlteracaoSenhaPreparada alteracao, CancellationToken ct);
}
