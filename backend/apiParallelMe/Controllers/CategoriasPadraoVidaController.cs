using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/vidas/categorias")]
public sealed class CategoriasPadraoVidaController(ICategoriasPadraoVida categorias) : ControllerBase
{
    public sealed record EdicaoCategoria([Required] CategoriaVidaRequest Dados, [Required, Length(8, 8)] byte[] VersaoGestao);
    public sealed record AtivacaoCategoria([Required] bool? Ativa, [Required, Length(8, 8)] byte[] VersaoGestao);

    [HttpGet]
    public async Task<IActionResult> Listar(Guid? id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        var itens = await categorias.ListarAsync(operador, id, pagina, ct);
        return itens is null ? Forbid() : Ok(itens);
    }

    [HttpPost]
    public Task<IActionResult> Criar(CategoriaVidaRequest dados, CancellationToken ct)
        => Aplicar(operador => categorias.CriarAsync(operador, dados, ct), criar: true);

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Editar(Guid id, EdicaoCategoria dados, CancellationToken ct)
        => Aplicar(operador => categorias.EditarAsync(operador, id, dados.Dados, dados.VersaoGestao, ct));

    [HttpPut("{id:guid}/ativacao")]
    public Task<IActionResult> AlterarAtivacao(Guid id, AtivacaoCategoria dados, CancellationToken ct)
        => Aplicar(operador => categorias.AlterarAtivacaoAsync(operador, id, dados.Ativa!.Value, dados.VersaoGestao, ct));

    private async Task<IActionResult> Aplicar(Func<Guid, Task<ResultadoCategoriaPadrao>> acao, bool criar = false)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        var resultado = await acao(operador);
        return resultado.Status switch
        {
            StatusCategoriaPadrao.Sucesso when criar => CreatedAtAction(nameof(Listar),
                new { id = resultado.Categoria!.CategoriaVidaId }, resultado.Categoria),
            StatusCategoriaPadrao.Sucesso => Ok(resultado.Categoria),
            StatusCategoriaPadrao.Proibido => Forbid(),
            StatusCategoriaPadrao.NaoEncontrado => NotFound(),
            StatusCategoriaPadrao.Conflito => Conflict(new { codigo = "CATEGORIA_PADRAO_CONFLITO" }),
            _ => throw new InvalidOperationException("Resultado de categoria desconhecido.")
        };
    }

    private bool Identificar(out Guid operador)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;
}
