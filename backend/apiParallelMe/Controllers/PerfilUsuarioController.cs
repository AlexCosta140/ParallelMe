using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
namespace apiParallelMe.Controllers;
[ApiController]
[Authorize]
[Route("api/usuarios/me")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PerfilUsuarioController(IPerfilUsuarioService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty) return Unauthorized();
        var perfil = await service.ObterAsync(id, ct);
        return perfil is null ? NotFound() : Ok(perfil);
    }
    [HttpPut]
    public async Task<IActionResult> Atualizar([FromBody] AtualizarPerfilUsuarioRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id) || id == Guid.Empty) return Unauthorized();
        return await service.AtualizarAsync(id, request, ct) ? NoContent() : Conflict();
    }
}
