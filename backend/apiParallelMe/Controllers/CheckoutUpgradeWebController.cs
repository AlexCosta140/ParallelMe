using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinaturas/{assinaturaId:guid}/upgrade")]
public sealed class CheckoutUpgradeWebController(FluxoPagamentos pagamentos) : ControllerBase
{
    [HttpPost("checkout")]
    public async Task<IActionResult> Criar(Guid assinaturaId, CheckoutUpgradeRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.PlanoId == Guid.Empty || dados.Idempotencia == Guid.Empty || decimal.Round(dados.ValorEsperado, 2) != dados.ValorEsperado)
            return BadRequest(new { codigo = "UPGRADE_DADOS_INVALIDOS" });

        var (resultado, checkout) = await pagamentos.CriarCheckoutUpgradeAsync(usuario, assinaturaId, dados.PlanoId,
            dados.ValorEsperado, dados.Idempotencia, ct);
        return resultado switch
        {
            ResultadoFinanceiro.Sucesso => Ok(checkout),
            ResultadoFinanceiro.NaoEncontrado => NotFound(),
            ResultadoFinanceiro.Proibido => Forbid(),
            ResultadoFinanceiro.Conflito => Conflict(new { codigo = "UPGRADE_COTACAO_OU_ESTADO_ALTERADO" }),
            _ => throw new InvalidOperationException("Resultado financeiro desconhecido.")
        };
    }

    [HttpGet("transacoes/{id:guid}")]
    public async Task<IActionResult> Obter(Guid assinaturaId, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var upgrade = await pagamentos.ObterUpgradeAsync(usuario, assinaturaId, id, ct);
        return upgrade is null ? NotFound() : Ok(upgrade);
    }

    [HttpGet("transacoes")]
    public async Task<IActionResult> Listar(Guid assinaturaId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var upgrades = await pagamentos.ListarUpgradesAsync(usuario, assinaturaId, pagina, ct);
        return upgrades is null ? NotFound() : Ok(upgrades);
    }

    [HttpGet("/api/admin/financeiro/upgrades/sem-aplicacao")]
    public async Task<IActionResult> SemAplicacao([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var upgrades = await pagamentos.ListarUpgradesSemAplicacaoAsync(operador, pagina, ct);
        return upgrades is null ? Forbid() : Ok(upgrades);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CheckoutUpgradeRequest(Guid PlanoId, Guid Idempotencia,
        [Range(typeof(decimal), "0.01", "9999999999.99")] decimal ValorEsperado);
}
