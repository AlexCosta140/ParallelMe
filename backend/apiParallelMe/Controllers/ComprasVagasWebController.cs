using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/vidas-adicionais")]
public sealed class ComprasVagasWebController(ComprasVagasWeb compras, FluxoPagamentos pagamentos) : ControllerBase
{
    private const string Estados = "PENDENTE|ATIVA|EXPIRADA|SEM_VAGAS|ESTORNADA";

    [HttpGet("cotacao")]
    public Task<IActionResult> Cotacao([Range(1, 20)] int vagas = 1, CancellationToken ct = default)
        => TitularAsync(u => compras.CotarAsync(u, vagas, ct));

    [HttpPost("compras")]
    public async Task<IActionResult> Comprar(DadosCompra dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty || dados.Valor != decimal.Round(dados.Valor, 2))
            return BadRequest(new { codigo = "COMPRA_VAGAS_DADOS_INVALIDOS" });
        var (resultado, checkout) = await pagamentos.ComprarVagasAsync(usuario, dados.Vagas, dados.Valor, dados.Idempotencia, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(checkout) : Responder(resultado);
    }

    [HttpGet("compras")]
    public Task<IActionResult> Listar([RegularExpression(Estados)] string? estado, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => TitularAsync(async u => await compras.ListarAsync(u, estado, pagina, ct));

    [HttpGet("compras/{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => TitularAsync(u => compras.ObterAsync(u, id, ct));

    [HttpGet("compras/vigentes")]
    public Task<IActionResult> Vigentes([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => TitularAsync(async u => await compras.ListarAsync(u, "ATIVA", pagina, ct));

    [HttpGet("compras/{id:guid}/eventos")]
    public Task<IActionResult> Eventos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => TitularAsync(u => compras.EventosAsync(u, id, pagina, ct));

    [HttpGet("/api/admin/comercial/vidas-adicionais/planos/{id:guid}/preco")]
    public Task<IActionResult> Preco(Guid id, CancellationToken ct)
        => AdministrarAsync(() => compras.PrecoAsync(id, ct), ct);

    [HttpPut("/api/admin/comercial/vidas-adicionais/planos/{id:guid}/preco")]
    public async Task<IActionResult> AlterarPreco(Guid id, DadosPreco dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (dados.ValorMensal != decimal.Round(dados.ValorMensal, 2) || dados.Motivo.Trim().Length < 10 ||
            dados.VersaoRegistro is { Length: not 8 })
            return BadRequest(new { codigo = "PRECO_VAGAS_DADOS_INVALIDOS" });
        var (resultado, preco) = await compras.AlterarPrecoAsync(operador, id, dados.ValorMensal, dados.Habilitado!.Value,
            dados.VersaoRegistro, dados.Motivo.Trim(), ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(preco) : Responder(resultado);
    }

    [HttpGet("/api/admin/comercial/vidas-adicionais/compras")]
    public Task<IActionResult> Administrativas([RegularExpression(Estados)] string? estado,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => AdministrarAsync(async () => await compras.ListarAsync(null, estado, pagina, ct), ct);

    [HttpGet("/api/admin/comercial/vidas-adicionais/compras/conciliacao")]
    public Task<IActionResult> Conciliacao([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => AdministrarAsync(async () => await compras.ListarAsync(null, "SEM_VAGAS", pagina, ct), ct);

    private async Task<IActionResult> TitularAsync<T>(Func<Guid, Task<T?>> acao) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await acao(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private async Task<IActionResult> AdministrarAsync<T>(Func<Task<T?>> acao, CancellationToken ct) where T : class
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await compras.PodeConsultarAsync(operador, ct))
            return Forbid();
        var dados = await acao();
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoFinanceiro resultado) => resultado switch
    {
        ResultadoFinanceiro.NaoEncontrado => NotFound(),
        ResultadoFinanceiro.Proibido => Forbid(),
        _ => Conflict(new { codigo = "VAGAS_WEB_ESTADO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record DadosCompra([Range(1, 20)] int Vagas,
        [Range(typeof(decimal), "0.01", "9999999999.99")] decimal Valor, Guid Idempotencia);
    public sealed record DadosPreco([Range(typeof(decimal), "0.01", "9999999.99")] decimal ValorMensal,
        [Required] bool? Habilitado, byte[]? VersaoRegistro, [Required, StringLength(500)] string Motivo);
}
