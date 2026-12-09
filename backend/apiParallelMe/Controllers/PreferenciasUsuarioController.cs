using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
namespace apiParallelMe.Controllers;
[ApiController]
[Authorize]
[Route("api/usuarios/me/preferencias")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PreferenciasUsuarioController(IPreferenciasUsuarioService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty) return Unauthorized();
        var dados = await service.ObterAsync(id, ct);
        return dados is null ? NotFound() : Ok(dados);
    }
    [HttpPut]
    public async Task<IActionResult> Atualizar([FromBody] AtualizarPreferenciasUsuarioRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty) return Unauthorized();
        return await service.AtualizarAsync(id, request, ct) ? NoContent() : Conflict();
    }
}
