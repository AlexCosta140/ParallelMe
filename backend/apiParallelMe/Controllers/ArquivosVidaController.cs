using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/arquivos")]
public sealed class ArquivosVidaController(IArquivosVida arquivos) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, Guid? historiaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default,
        [StringLength(120)] string? nome = null,
        [RegularExpression("^(imagem|audio|video|pdf)$")] string? categoria = null,
        DateTimeOffset? desde = null, DateTimeOffset? antesDe = null)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        if (desde.HasValue && antesDe.HasValue && desde.Value >= antesDe.Value)
            return BadRequest(new { codigo = "PERIODO_ARQUIVOS_INVALIDO" });

        var itens = await arquivos.ListarArquivosAsync(usuario, vidaId, historiaId, pagina, ct, nome, categoria,
            desde?.UtcDateTime, antesDe?.UtcDateTime);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("{arquivoId:guid}")]
    public async Task<IActionResult> Baixar(Guid vidaId, Guid arquivoId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var anexo = await arquivos.BaixarArquivoAsync(usuario, vidaId, arquivoId, ct);
        if (anexo is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(anexo.Conteudo, FormatosMidiaHistoria.Binario, anexo.NomeOriginal);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
