using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.DTOs.IA;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/ia/personalidades")]
public sealed class PersonalidadesIaController(IPersonalidadesIa personalidades) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Catalogo(CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var catalogo = await personalidades.CatalogoAsync(usuario, ct);
        return catalogo is null ? NotFound() : Ok(catalogo);
    }

    [HttpGet("preferencia")]
    [HttpGet("~/api/vidas/{vidaId:guid}/personalidade")]
    [HttpGet("~/api/vidas/{vidaId:guid}/conversas/{conversaId:guid}/personalidade")]
    public async Task<IActionResult> Consultar([FromRoute] Guid? vidaId, [FromRoute] Guid? conversaId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (acessivel, efetiva) = await personalidades.ConsultarAsync(usuario, vidaId, conversaId, ct);
        if (!acessivel)
            return NotFound();
        return efetiva is null ? NoContent() : Ok(efetiva);
    }

    [HttpPut("preferencia")]
    [HttpPut("~/api/vidas/{vidaId:guid}/personalidade")]
    [HttpPut("~/api/vidas/{vidaId:guid}/conversas/{conversaId:guid}/personalidade")]
    public Task<IActionResult> Definir([FromRoute] Guid? vidaId, [FromRoute] Guid? conversaId,
        PersonalidadeIaRequest dados, CancellationToken ct)
        => Configurar(vidaId, conversaId, dados, ct);

    [HttpDelete("preferencia")]
    [HttpDelete("~/api/vidas/{vidaId:guid}/personalidade")]
    [HttpDelete("~/api/vidas/{vidaId:guid}/conversas/{conversaId:guid}/personalidade")]
    public Task<IActionResult> Remover([FromRoute] Guid? vidaId, [FromRoute] Guid? conversaId, CancellationToken ct)
        => Configurar(vidaId, conversaId, null, ct);

    private async Task<IActionResult> Configurar(Guid? vida, Guid? conversa, PersonalidadeIaRequest? dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        return await personalidades.ConfigurarAsync(usuario, vida, conversa, dados, ct) switch
        {
            ResultadoPersonalidadeIa.Sucesso => NoContent(),
            ResultadoPersonalidadeIa.NaoEncontrada => NotFound(),
            ResultadoPersonalidadeIa.ConfiguracaoInvalida => BadRequest(new { codigo = "IA_PERSONALIDADE_INVALIDA" }),
            _ => throw new InvalidOperationException("Resultado de personalidade desconhecido.")
        };
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
