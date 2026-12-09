using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.DTOs.Privacidade;

namespace apiParallelMe.Controllers;

[ApiController]
[Route("api/privacidade")]
public class PrivacidadeController : ControllerBase
{
    private readonly IPoliticasPrivacidadeService _politicasService;

    public PrivacidadeController(
        IPoliticasPrivacidadeService politicasService)
    {
        _politicasService = politicasService;
    }

    [AllowAnonymous]
    [HttpGet("politicas-obrigatorias")]
    [ProducesResponseType(
        typeof(IReadOnlyList<PoliticaObrigatoriaResponse>),
        StatusCodes.Status200OK)]
    public async Task<IActionResult> ObterPoliticasObrigatorias(
        CancellationToken cancellationToken)
    {
        // Evita que uma resposta antiga seja reutilizada
        // após a publicação de uma nova versão dos documentos.
        Response.Headers["Cache-Control"] = "no-store";

        var politicas = await _politicasService
            .ObterObrigatoriasVigentesAsync(cancellationToken);

        return Ok(politicas);
    }
}