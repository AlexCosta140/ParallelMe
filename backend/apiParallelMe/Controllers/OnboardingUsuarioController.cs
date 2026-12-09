using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
namespace apiParallelMe.Controllers;
[ApiController]
[Authorize]
[Route("api/usuarios/me/onboarding")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OnboardingUsuarioController(IOnboardingUsuarioService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty) return Unauthorized();
        var dados = await service.ObterAsync(id, ct);
        return dados is null ? NotFound() : Ok(dados);
    }
    [HttpPost("{etapaId:int}/acao")]
    public async Task<IActionResult> Aplicar(int etapaId, [FromBody] AcaoOnboardingRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty) return Unauthorized();
        return (await service.AplicarAsync(id, etapaId, request, ct)) switch
        {
            ResultadoAcaoOnboarding.Sucesso => NoContent(),
            ResultadoAcaoOnboarding.NaoEncontrado => NotFound(),
            _ => Conflict()
        };
    }
}
