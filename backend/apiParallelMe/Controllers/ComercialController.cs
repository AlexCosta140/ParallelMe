using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial")]
public sealed class ComercialController(IConsultasComerciais consultas) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("planos")]
    public async Task<IActionResult> Planos(CancellationToken ct) => Ok(await consultas.PlanosAsync(ct));

    [AllowAnonymous]
    [HttpGet("creditos/pacotes")]
    public async Task<IActionResult> PacotesCreditos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Ok(await consultas.PacotesCreditosAsync(pagina, ct));

    [AllowAnonymous]
    [HttpGet("armazenamento/pacotes")]
    public async Task<IActionResult> PacotesArmazenamento([Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) => Ok(await consultas.PacotesArmazenamentoAsync(pagina, ct));

    [HttpGet("assinatura")]
    public async Task<IActionResult> Assinatura(CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var assinatura = await consultas.AssinaturaAsync(usuario, ct);
        return assinatura is null ? NotFound() : Ok(assinatura);
    }

    [HttpGet("creditos/saldo")]
    public async Task<IActionResult> SaldoCreditos(CancellationToken ct)
        => Identificar(out var usuario) ? Ok(await consultas.SaldoCreditosAsync(usuario, ct)) : Unauthorized();

    [HttpGet("creditos/consumo")]
    public async Task<IActionResult> Consumo([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Ok(await consultas.ConsumoAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpGet("armazenamento/cota")]
    public async Task<IActionResult> Cota(CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var cota = await consultas.ArmazenamentoAsync(usuario, ct);
        return cota is null ? NotFound() : Ok(cota);
    }

    [HttpGet("pagamentos")]
    public async Task<IActionResult> Pagamentos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Identificar(out var usuario) ? Ok(await consultas.PagamentosAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpGet("pagamentos/{id:guid}")]
    public async Task<IActionResult> Pagamento(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var pagamento = await consultas.PagamentoAsync(usuario, id, ct);
        return pagamento is null ? NotFound() : Ok(pagamento);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
