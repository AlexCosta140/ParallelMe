using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/lojas/app-store")]
public sealed class VerificacaoAppStoreController(VerificacaoAppStore verificacao) : ControllerBase
{
    [HttpGet("vinculo")]
    public IActionResult Vinculo() =>
        Identificar(out var usuario) ? Ok(verificacao.Vinculo(usuario)) : Unauthorized();

    [HttpPost("verificacoes")]
    [EnableRateLimiting("GeracaoConversa")]
    public async Task<IActionResult> Verificar(CompraAppStore dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var (resultado, compra) = await verificacao.VerificarAsync(usuario, dados.Transacao, ct);
        return resultado switch
        {
            ResultadoFinanceiro.Sucesso => Ok(compra),
            ResultadoFinanceiro.NaoEncontrado => NotFound(),
            _ => Conflict(new { codigo = "APP_STORE_COMPRA_INCOMPATIVEL" })
        };
    }

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CompraAppStore([Required, StringLength(32), RegularExpression("[0-9]+")] string Transacao);
}
