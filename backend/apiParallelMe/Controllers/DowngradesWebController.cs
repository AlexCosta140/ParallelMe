using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinaturas/{assinatura:guid}/mudancas")]
public sealed class DowngradesWebController(DowngradesWeb downgrades, FluxoPagamentos pagamentos) : ControllerBase
{
    [HttpGet("opcoes")]
    public Task<IActionResult> Opcoes(Guid assinatura, CancellationToken ct)
        => Ler(async u => await downgrades.OpcoesAsync(u, assinatura, ct));

    [HttpGet("opcoes/{plano:guid}/impacto")]
    public Task<IActionResult> Impacto(Guid assinatura, Guid plano, CancellationToken ct)
        => Ler(u => downgrades.ImpactoAsync(u, assinatura, plano, ct));

    [HttpGet]
    public Task<IActionResult> Historico(Guid assinatura, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Ler(async u => await downgrades.HistoricoAsync(u, assinatura, pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid assinatura, Guid id, CancellationToken ct)
        => Ler(u => downgrades.ObterAsync(u, assinatura, id, ct));

    [HttpPost]
    public async Task<IActionResult> Agendar(Guid assinatura, AgendarDowngrade dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.PlanoDestinoId == Guid.Empty || dados.AlteracaoId == Guid.Empty)
            return BadRequest(new { codigo = "MUDANCA_PLANO_DADOS_INVALIDOS" });
        var (resultado, registro) = await downgrades.AgendarAsync(usuario, assinatura, dados.PlanoDestinoId, dados.AlteracaoId, ct);
        return resultado == ResultadoFinanceiro.Sucesso
            ? CreatedAtAction(nameof(Obter), new { assinatura, id = registro!.Id }, registro)
            : Responder(resultado);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancelar(Guid assinatura, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await downgrades.CancelarAsync(usuario, assinatura, id, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? NoContent() : Responder(resultado);
    }

    [HttpPost("{id:guid}/checkout")]
    public async Task<IActionResult> Checkout(Guid assinatura, Guid id, CriarCheckout dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CHECKOUT_DADOS_INVALIDOS" });
        var (resultado, checkout) = await pagamentos.PagarDowngradeAsync(usuario, assinatura, id, dados.Idempotencia, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(checkout) : Responder(resultado);
    }

    [HttpGet("/api/admin/comercial/mudancas-plano/fila")]
    public Task<IActionResult> Fila([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Administrar(async () => await downgrades.FilaAsync(pagina, ct), ct);

    [HttpGet("/api/admin/comercial/mudancas-plano/{id:guid}")]
    public Task<IActionResult> Registro(Guid id, CancellationToken ct)
        => Administrar(() => downgrades.RegistroAsync(id, ct), ct);

    [HttpGet("/api/admin/comercial/mudancas-plano/resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => Administrar(async () => await downgrades.ResumoAsync(ct), ct);

    private async Task<IActionResult> Ler<T>(Func<Guid, Task<T?>> acao) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    private async Task<IActionResult> Administrar<T>(Func<Task<T?>> acao, CancellationToken ct) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (!await downgrades.PodeConsultarAsync(usuario, ct))
            return Forbid();
        var resultado = await acao();
        return resultado is null ? NotFound() : Ok(resultado);
    }

    private IActionResult Responder(ResultadoFinanceiro resultado)
        => resultado == ResultadoFinanceiro.NaoEncontrado ? NotFound() :
            Conflict(new { codigo = "MUDANCA_PLANO_ESTADO_INCOMPATIVEL" });

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record AgendarDowngrade(Guid AlteracaoId, Guid PlanoDestinoId);
    public sealed record CriarCheckout(Guid Idempotencia);
}
