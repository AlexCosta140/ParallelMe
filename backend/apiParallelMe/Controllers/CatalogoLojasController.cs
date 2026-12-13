using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/comercial/lojas")]
public sealed class CatalogoLojasController(CatalogoLojas catalogo) : ControllerBase
{
    private const string Lojas = "GOOGLE_PLAY|APP_STORE";
    private const string Identidade = "[A-Za-z0-9][A-Za-z0-9._-]*";
    private const string BaseGoogle = "[a-z0-9][a-z0-9-]*";

    [HttpGet("/api/comercial/lojas/{loja}/produtos")]
    public async Task<IActionResult> Ofertas([RegularExpression(Lojas)] string loja,
        [Required, RegularExpression(Identidade), StringLength(160)] string aplicativo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        Ok(await catalogo.OfertasAsync(loja, aplicativo, pagina, ct));

    [HttpGet("{loja}/produtos")]
    public Task<IActionResult> Listar([RegularExpression(Lojas)] string loja, bool? ativo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        LerAsync(() => catalogo.ListarAsync(loja, ativo, pagina, ct), ct);

    [HttpGet("produtos/{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) => LerAsync(() => catalogo.ObterAsync(id, ct), ct);

    [HttpPost("{loja}/produtos")]
    public async Task<IActionResult> Criar([RegularExpression(Lojas)] string loja, CadastrarProduto dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (dados.PlanoId == Guid.Empty || (loja == "GOOGLE_PLAY") != !string.IsNullOrEmpty(dados.PlanoBase))
            return BadRequest(new { codigo = "PRODUTO_LOJA_IDENTIDADE_INVALIDA" });
        var id = Guid.NewGuid();
        var resultado = await catalogo.CriarAsync(operador, id, dados.PlanoId, loja, dados.Aplicativo, dados.Produto,
            dados.PlanoBase ?? "", ct);
        return resultado == ResultadoFinanceiro.Sucesso
            ? CreatedAtAction(nameof(Obter), new { id }, new { produtoLojaId = id })
            : Responder(resultado);
    }

    [HttpPut("produtos/{id:guid}/publicacao")]
    public async Task<IActionResult> Publicar(Guid id, PublicarProduto dados, CancellationToken ct) =>
        Identificar(out var operador)
            ? Responder(await catalogo.PublicarAsync(operador, id, dados.Versao, dados.Ativo!.Value, ct))
            : Unauthorized();

    private async Task<IActionResult> LerAsync<T>(Func<Task<T>> ler, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await catalogo.PodeConsultarAsync(operador, ct))
            return Forbid();
        var dados = await ler();
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoFinanceiro resultado) => resultado switch
    {
        ResultadoFinanceiro.Sucesso => NoContent(),
        ResultadoFinanceiro.Proibido => Forbid(),
        ResultadoFinanceiro.NaoEncontrado => NotFound(),
        _ => Conflict(new { codigo = "PRODUTO_LOJA_CONFLITO" })
    };

    private bool Identificar(out Guid operador) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;

    public sealed record CadastrarProduto(Guid PlanoId,
        [Required, RegularExpression(Identidade), StringLength(160)] string Aplicativo,
        [Required, RegularExpression(Identidade), StringLength(160)] string Produto,
        [RegularExpression(BaseGoogle), StringLength(64)] string? PlanoBase);
    public sealed record PublicarProduto([Required, MinLength(8), MaxLength(8)] byte[] Versao, [Required] bool? Ativo);
}
