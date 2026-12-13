using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Seguranca;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/autenticacao/sessoes")]
public sealed class SessoesController(IGestaoSessoes sessoes) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) ||
            !Guid.TryParse(User.FindFirst("sid")?.Value, out var atual))
            return Unauthorized();

        return Ok(await sessoes.ListarAsync(usuario, atual, pagina, ct));
    }

    [HttpDelete("{sessaoId:guid}")]
    public async Task<IActionResult> Encerrar(Guid sessaoId, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario))
            return Unauthorized();

        return await sessoes.EncerrarAsync(usuario, sessaoId, ct) ? NoContent() : NotFound();
    }
}
