using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api")]
public sealed class PagamentosController(FluxoPagamentos pagamentos) : ControllerBase
{
    [HttpPost("comercial/checkout")]
    public async Task<IActionResult> Checkout(CheckoutRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.ProdutoId == Guid.Empty || dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CHECKOUT_DADOS_INVALIDOS" });

        var (resultado, checkout) = await pagamentos.CriarCheckoutAsync(usuario, dados, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(checkout) : Responder(resultado);
    }

    [HttpPost("comercial/pagamentos/{id:guid}/simulacao")]
    public async Task<IActionResult> Simular(Guid id, SimularPagamento dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await pagamentos.SimularAsync(usuario, id, dados.Aprovar!.Value, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? NoContent() : Responder(resultado);
    }

    public sealed record SimularPagamento([System.ComponentModel.DataAnnotations.Required] bool? Aprovar);

    [HttpPost("admin/pagamentos/{id:guid}/estornos")]
    public async Task<IActionResult> Estornar(Guid id, EstornoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty || decimal.Round(dados.Valor, 2) != dados.Valor)
            return BadRequest(new { codigo = "ESTORNO_DADOS_INVALIDOS" });

        var (resultado, estorno) = await pagamentos.EstornarAsync(usuario, id, dados, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(estorno) : Responder(resultado);
    }

    [AllowAnonymous]
    [RequestSizeLimit(32768)]
    [HttpPost("pagamentos/mercado-pago/webhook")]
    public async Task<IActionResult> Notificacao([FromQuery(Name = "data.id")] string? id,
        [FromHeader(Name = "x-request-id")] string? requestId,
        [FromHeader(Name = "x-signature")] string? assinatura, CancellationToken ct)
    {
        if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var pagamento) || pagamento <= 0 ||
            requestId is null || assinatura is null)
            return Unauthorized();

        return await pagamentos.ProcessarNotificacaoAsync(pagamento, requestId, assinatura, ct)
            ? Ok() : Unauthorized();
    }

    private IActionResult Responder(ResultadoFinanceiro resultado) => resultado switch
    {
        ResultadoFinanceiro.NaoEncontrado => NotFound(),
        ResultadoFinanceiro.Proibido => Forbid(),
        ResultadoFinanceiro.Conflito => Conflict(new { codigo = "PAGAMENTO_ESTADO_INCOMPATIVEL" }),
        _ => throw new InvalidOperationException("Resultado financeiro desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
