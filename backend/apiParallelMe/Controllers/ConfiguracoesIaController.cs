using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.IA;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/ia/configuracoes")]
public sealed class ConfiguracoesIaController(IConsultaAdministrativaIa consulta) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([RegularExpression("^[ABC]$")] string? plano, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var configuracoes = await consulta.ListarAsync(operador, plano, ct);
        return configuracoes is null ? Forbid() : Ok(configuracoes);
    }
}
