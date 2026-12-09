using ParallelMe.Application.DTOs.Usuarios;
namespace ParallelMe.Application.Abstractions.Usuarios;
public interface IOnboardingUsuarioRepository
{
    Task<OnboardingUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default);
    Task<ResultadoAcaoOnboarding> AplicarAsync(Guid id, int etapaId, AcaoOnboardingRequest request, CancellationToken ct = default);
}
