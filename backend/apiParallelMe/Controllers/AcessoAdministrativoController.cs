using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/me/permissoes")]
public sealed class AcessoAdministrativoController(IConsultaAcessoAdministrativo acesso) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        var permissoes = await acesso.ListarPermissoesAsync(usuario, ct);
        return permissoes is null ? Forbid() : Ok(permissoes);
    }
}
