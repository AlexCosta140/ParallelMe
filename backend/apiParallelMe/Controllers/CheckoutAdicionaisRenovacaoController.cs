using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinaturas/{assinatura:guid}/renovacao/adicionais")]
public sealed class CheckoutAdicionaisRenovacaoController(FluxoPagamentos pagamentos) : ControllerBase
{
    [HttpPost("checkout")]
    public async Task<IActionResult> Checkout(Guid assinatura, ConfirmarCheckout dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CHECKOUT_DADOS_INVALIDOS" });

        var (resultado, checkout) = await pagamentos.RenovarComAdicionaisAsync(usuario, assinatura, dados.Idempotencia,
            new(dados.Versao, dados.ValorEsperado), ct);
        return resultado switch
        {
            ResultadoFinanceiro.Sucesso => Ok(checkout),
            ResultadoFinanceiro.NaoEncontrado => NotFound(),
            _ => Conflict(new { codigo = "RENOVACAO_ADICIONAIS_ESTADO_OU_PRECO_ALTERADO" })
        };
    }

    [HttpGet("pagamentos/{transacao:guid}")]
    public async Task<IActionResult> Pagamento(Guid assinatura, Guid transacao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await pagamentos.ConsultarAdicionaisPagosAsync(usuario, assinatura, transacao, ct) is { } pedido
            ? Ok(pedido) : NotFound();
    }

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record ConfirmarCheckout(Guid Idempotencia, [Required, MinLength(8), MaxLength(8)] byte[] Versao,
        [Range(typeof(decimal), "0.01", "9999999999.99")] decimal ValorEsperado);
}
