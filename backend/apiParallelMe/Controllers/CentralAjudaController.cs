using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Repositories.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte/categorias")]
public sealed class CentralAjudaController(CentralAjuda central) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Categorias(bool? ativa, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        LerAsync(() => central.CategoriasAsync(ativa, pagina, ct), ct);

    [HttpGet("{id:int:min(1):max(32767)}")]
    public Task<IActionResult> Categoria(short id, CancellationToken ct) =>
        LerAsync(() => central.CategoriaAsync(id, ct), ct);

    [HttpGet("{id:int:min(1):max(32767)}/impacto")]
    public Task<IActionResult> Impacto(short id, CancellationToken ct) =>
        LerAsync(() => central.ImpactoAsync(id, ct), ct);

    [HttpPost]
    public async Task<IActionResult> Criar(CriarCategoria dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (estado, id) = await central.CriarAsync(operador, dados.Codigo, dados.Nome.Trim(), dados.Descricao?.Trim(), dados.Ordem, ct);
        return estado == ResultadoEditorial.Sucesso
            ? CreatedAtAction(nameof(Categoria), new { id }, new { categoriaId = id })
            : Responder(estado);
    }

    [HttpPut("{id:int:min(1):max(32767)}")]
    public async Task<IActionResult> Editar(short id, EditarCategoria dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (estado, _) = await central.EditarAsync(operador, id, dados.Nome.Trim(), dados.Descricao?.Trim(), dados.Ordem,
            dados.Ativa!.Value, dados.VersaoRegistro, ct);
        return Responder(estado);
    }

    [AllowAnonymous]
    [HttpGet("/api/suporte/pesquisa-artigos")]
    public async Task<IActionResult> Pesquisar([Required, StringLength(120, MinimumLength = 3)] string termo,
        [Range(1, short.MaxValue)] short? categoria, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        var consulta = termo.Trim();
        if (consulta.Length < 3)
            return BadRequest(new { codigo = "TERMO_AJUDA_INSUFICIENTE" });
        return Ok(await central.PesquisarAsync(consulta, categoria, pagina, ct));
    }

    [AllowAnonymous]
    [HttpGet("/api/suporte/artigos/{slug}/relacionados")]
    public async Task<IActionResult> Relacionados([StringLength(180)] string slug, CancellationToken ct) =>
        await central.RelacionadosAsync(slug, ct) is { } dados ? Ok(dados) : NotFound();

    private async Task<IActionResult> LerAsync<T>(Func<Task<T>> ler, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await central.PermitidoAsync(operador, ct))
            return Forbid();
        var dados = await ler();
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoEditorial estado) => estado switch
    {
        ResultadoEditorial.Sucesso => NoContent(),
        ResultadoEditorial.NaoEncontrado => NotFound(),
        ResultadoEditorial.Proibido => Forbid(),
        _ => Conflict(new { codigo = "CATEGORIA_AJUDA_CONFLITO" })
    };

    private bool Identificar(out Guid operador) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;

    public sealed record CriarCategoria([Required, RegularExpression("[A-Z0-9_]+"), StringLength(40)] string Codigo,
        [Required, StringLength(120)] string Nome, [StringLength(400)] string? Descricao,
        [Range(0, short.MaxValue)] short Ordem);
    public sealed record EditarCategoria([Required, StringLength(120)] string Nome, [StringLength(400)] string? Descricao,
        [Range(0, short.MaxValue)] short Ordem, [Required] bool? Ativa,
        [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
}
