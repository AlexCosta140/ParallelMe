using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/historias/{historiaId:guid}/capa")]
public sealed class CapasHistoriasController(IHistoriaRepository historias) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obter(Guid vidaId, Guid historiaId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var capa = await historias.ObterCapaAsync(usuario, vidaId, historiaId, ct);
        if (capa is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(capa.Conteudo, capa.ContentType);
    }

    [HttpPut("{arquivoId:guid}")]
    public Task<IActionResult> Definir(Guid vidaId, Guid historiaId, Guid arquivoId, CancellationToken ct)
        => Atualizar(vidaId, historiaId, arquivoId, ct);

    [HttpDelete]
    public Task<IActionResult> Remover(Guid vidaId, Guid historiaId, CancellationToken ct)
        => Atualizar(vidaId, historiaId, null, ct);

    private async Task<IActionResult> Atualizar(Guid vida, Guid historia, Guid? arquivo, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        return await historias.DefinirCapaAsync(usuario, vida, historia, arquivo, ct) switch
        {
            ResultadoAnexoHistoria.Sucesso => NoContent(),
            ResultadoAnexoHistoria.NaoEncontrado => NotFound(),
            ResultadoAnexoHistoria.Proibido => Forbid(),
            ResultadoAnexoHistoria.ArquivoInvalido => BadRequest(new { codigo = "HISTORIA_CAPA_IMAGEM_INVALIDA" }),
            _ => throw new InvalidOperationException("Resultado de capa desconhecido.")
        };
    }

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
