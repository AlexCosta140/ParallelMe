using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Usuarios;
public sealed class OnboardingUsuarioService(IOnboardingUsuarioRepository repo) : IOnboardingUsuarioService
{
    public Task<OnboardingUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default) => repo.ObterAsync(id, ct);
    public Task<ResultadoAcaoOnboarding> AplicarAsync(Guid id, int etapaId, AcaoOnboardingRequest request, CancellationToken ct = default)
    {
        if (etapaId <= 0 || request.Acao is not ("INICIAR" or "CONCLUIR" or "PULAR" or "REABRIR") ||
            (request.Acao == "REABRIR" ? request.QuantidadeReaberturasEsperada is null or < 0 or > short.MaxValue : request.QuantidadeReaberturasEsperada != null))
            throw new DadosInvalidosException("Ação de onboarding inválida.");
        return repo.AplicarAsync(id, etapaId, request, ct);
    }
}
