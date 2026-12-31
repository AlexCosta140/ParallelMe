using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Application.DTOs.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinatura/cancelamento")]
public sealed class CancelamentoAssinaturaController(ICancelamentoAssinatura cancelamento) : ControllerBase
{
    [HttpPut]
    public Task<IActionResult> Agendar(CancellationToken ct) => Alterar(true, ct);

    [HttpDelete]
    public Task<IActionResult> Desfazer(CancellationToken ct) => Alterar(false, ct);

    private async Task<IActionResult> Alterar(bool cancelar, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        var (resultado, assinatura) = await cancelamento.AlterarAsync(usuario, cancelar, ct);
        return resultado switch
        {
            ResultadoCancelamentoAssinatura.Sucesso => Ok(assinatura),
            ResultadoCancelamentoAssinatura.NaoEncontrada => NotFound(),
            ResultadoCancelamentoAssinatura.Conflito => Conflict(new { codigo = "ASSINATURA_CANCELAMENTO_INDISPONIVEL" }),
            _ => throw new InvalidOperationException("Resultado de cancelamento desconhecido.")
        };
    }
}
