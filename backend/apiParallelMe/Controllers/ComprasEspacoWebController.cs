using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/armazenamento")]
public sealed class ComprasEspacoWebController(ComprasEspacoWeb compras, FluxoPagamentos pagamentos) : ControllerBase
{
    private const string Estados = "PENDENTE|ATIVA|EXPIRADA|SEM_COTA|ESTORNADA";

    [HttpGet("pacotes/{pacote:int:min(1)}/cotacao")]
    public Task<IActionResult> Cotacao(int pacote, CancellationToken ct)
        => TitularAsync(u => compras.CotarAsync(u, pacote, ct));

    [HttpPost("compras")]
    public async Task<IActionResult> Comprar(DadosCompra dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty || dados.Valor != decimal.Round(dados.Valor, 2))
            return BadRequest(new { codigo = "COMPRA_ESPACO_DADOS_INVALIDOS" });
        var (resultado, checkout) = await pagamentos.ComprarEspacoAsync(usuario, dados.PacoteId, dados.Valor, dados.Idempotencia, ct);
        return resultado switch
        {
            ResultadoFinanceiro.Sucesso => Ok(checkout),
            ResultadoFinanceiro.NaoEncontrado => NotFound(),
            _ => Conflict(new { codigo = "COMPRA_ESPACO_REQUER_NOVA_COTACAO" })
        };
    }

    [HttpGet("compras")]
    public Task<IActionResult> Compras([RegularExpression(Estados)] string? estado,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => TitularAsync(async u => await compras.ListarAsync(u, estado, pagina, ct));

    [HttpGet("compras/{id:guid}")]
    public Task<IActionResult> Compra(Guid id, CancellationToken ct)
        => TitularAsync(u => compras.ObterAsync(u, id, ct));

    [HttpGet("compras/{id:guid}/eventos")]
    public Task<IActionResult> Eventos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => TitularAsync(u => compras.EventosAsync(u, id, pagina, ct));

    [HttpGet("compras/vigentes")]
    public Task<IActionResult> Vigentes([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => TitularAsync(async u => await compras.ListarAsync(u, "ATIVA", pagina, ct));

    [HttpGet("/api/admin/comercial/compras-espaco")]
    public Task<IActionResult> Administrativas([RegularExpression(Estados)] string? estado,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => AdministrarAsync(async () => await compras.ListarAsync(null, estado, pagina, ct), ct);

    [HttpGet("/api/admin/comercial/compras-espaco/{id:guid}")]
    public Task<IActionResult> Registro(Guid id, CancellationToken ct)
        => AdministrarAsync(() => compras.ObterAsync(null, id, ct), ct);

    [HttpGet("/api/admin/comercial/compras-espaco/conciliacao")]
    public Task<IActionResult> Conciliacao([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => AdministrarAsync(async () => await compras.ListarAsync(null, "SEM_COTA", pagina, ct), ct);

    [HttpGet("/api/admin/comercial/compras-espaco/resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => AdministrarAsync(async () => await compras.ResumoAsync(ct), ct);

    private async Task<IActionResult> TitularAsync<T>(Func<Guid, Task<T?>> acao) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await acao(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private async Task<IActionResult> AdministrarAsync<T>(Func<Task<T?>> acao, CancellationToken ct) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (!await compras.PodeConsultarAsync(usuario, ct))
            return Forbid();
        var dados = await acao();
        return dados is null ? NotFound() : Ok(dados);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record DadosCompra([Range(1, int.MaxValue)] int PacoteId,
        [Range(typeof(decimal), "0.01", "9999999999.99")] decimal Valor, Guid Idempotencia);
}
