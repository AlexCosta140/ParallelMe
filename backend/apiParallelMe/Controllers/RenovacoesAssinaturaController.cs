using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinaturas/{id:guid}/renovacao")]
public sealed class RenovacoesAssinaturaController(RenovacoesAssinatura renovacoes, FluxoPagamentos pagamentos) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Situacao(Guid id, CancellationToken ct)
        => LerAsync(u => renovacoes.SituacaoAsync(u, id, ct));

    [HttpGet("ciclos")]
    public Task<IActionResult> Ciclos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => LerAsync(u => renovacoes.CiclosAsync(u, id, pagina, ct));

    [HttpGet("ciclos/{ciclo:guid}")]
    public Task<IActionResult> Ciclo(Guid id, Guid ciclo, CancellationToken ct)
        => LerAsync(u => renovacoes.CicloAsync(u, id, ciclo, ct));

    [HttpGet("historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => LerAsync(u => renovacoes.EventosAsync(u, id, pagina, ct));

    [HttpPost("checkout")]
    public async Task<IActionResult> Checkout(Guid id, DadosCheckout dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CHECKOUT_DADOS_INVALIDOS" });
        var (resultado, checkout) = await pagamentos.RenovarAsync(usuario, id, dados.Idempotencia, ct);
        return resultado switch
        {
            ResultadoFinanceiro.Sucesso => Ok(checkout),
            ResultadoFinanceiro.NaoEncontrado => NotFound(),
            _ => Conflict(new { codigo = "PAGAMENTO_ESTADO_INCOMPATIVEL" })
        };
    }

    private async Task<IActionResult> LerAsync<T>(Func<Guid, Task<T?>> acao) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await acao(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record DadosCheckout(Guid Idempotencia);
}
