using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/historias/{historiaId:guid}/anexos")]
public sealed class MidiaHistoriaController(IMidiaHistoria midias) : ControllerBase
{
    [HttpGet("~/api/comercial/armazenamento/formatos-anexos")]
    public IActionResult Formatos() => Ok(new
    {
        limiteBytes = FormatosMidiaHistoria.LimiteBytes,
        reconhecidos = FormatosMidiaHistoria.Reconhecidos,
        tipoPadrao = FormatosMidiaHistoria.Binario
    });

    [HttpGet("midias")]
    public async Task<IActionResult> Listar(Guid vidaId, Guid historiaId,
        [RegularExpression("imagem|audio|video|documento|outro")] string? categoria,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var itens = await midias.ListarMidiasAsync(usuario, vidaId, historiaId, categoria, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("{arquivoId:guid}/metadados")]
    public async Task<IActionResult> Metadados(Guid vidaId, Guid historiaId, Guid arquivoId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var arquivo = await midias.ObterMidiaAsync(usuario, vidaId, historiaId, arquivoId, ct);
        return arquivo is null ? NotFound() : Ok(arquivo);
    }

    [HttpGet("{arquivoId:guid}/visualizacao")]
    public async Task<IActionResult> Visualizar(Guid vidaId, Guid historiaId, Guid arquivoId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var arquivo = await midias.VisualizarMidiaAsync(usuario, vidaId, historiaId, arquivoId, ct);
        if (arquivo is null)
            return NotFound();
        if (arquivo.Conteudo is null || !FormatosMidiaHistoria.PodeVisualizar(arquivo.TipoMime))
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        return File(arquivo.Conteudo, arquivo.TipoMime, enableRangeProcessing: true);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
