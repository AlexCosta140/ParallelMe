using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.IA;
using apiParallelMe.Services;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/conversas/{conversaId:guid}/exportacao")]
public sealed class ExportacaoConversaController(IExportacaoConversa exportacao) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Baixar(Guid vidaId, Guid conversaId, Guid? compartilhamentoId, long? de, long? ate,
        [RegularExpression("pdf|txt|md")] string formato = "txt", CancellationToken ct = default)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        if (de is <= 0 || ate is <= 0 || (de.HasValue && ate.HasValue && de > ate))
            return BadRequest(new { codigo = "CONVERSA_EXPORTACAO_INTERVALO_INVALIDO" });

        var (resultado, conteudo) = await exportacao.ExportarAsync(usuario, vidaId, conversaId, compartilhamentoId, de, ate, ct);
        if (resultado == ResultadoExportacaoConversa.LimiteExcedido)
            return StatusCode(413, new { codigo = "CONVERSA_EXPORTACAO_EXCEDE_LIMITE" });
        if (conteudo is null)
            return NotFound();

        var documento = DocumentoConversa.Gerar(conteudo, formato, ct);
        if (documento is null)
            return StatusCode(413, new { codigo = "CONVERSA_EXPORTACAO_EXCEDE_LIMITE" });

        var (arquivo, mime) = documento.Value;
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(arquivo, mime, $"parallelme-conversa-{conversaId:N}.{formato}");
    }
}
