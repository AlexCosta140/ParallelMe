using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/{modulo:regex(^(historias|memorias)$)}/categorias")]
public sealed class CategoriasConteudoController(ICategoriasConteudo categorias) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, string modulo, bool incluirInativas = false,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await categorias.ListarAsync(usuario, vidaId, Tipo(modulo), incluirInativas, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpPost]
    public Task<IActionResult> Criar(Guid vidaId, string modulo, CategoriaConteudoRequest dados, CancellationToken ct)
        => Gravar(vidaId, modulo, null, dados, ct);

    [HttpPut("{categoriaId:guid}")]
    public Task<IActionResult> Editar(Guid vidaId, string modulo, Guid categoriaId, CategoriaConteudoRequest dados,
        CancellationToken ct)
        => Gravar(vidaId, modulo, categoriaId, dados, ct);

    [HttpDelete("{categoriaId:guid}")]
    public Task<IActionResult> Desativar(Guid vidaId, string modulo, Guid categoriaId, CancellationToken ct)
        => Gravar(vidaId, modulo, categoriaId, null, ct);

    private async Task<IActionResult> Gravar(Guid vida, string modulo, Guid? categoria, CategoriaConteudoRequest? dados,
        CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        if (dados is not null && string.IsNullOrWhiteSpace(dados.Nome))
            return BadRequest(new { codigo = "CATEGORIA_NOME_OBRIGATORIO" });

        var (resultado, id) = await categorias.GravarAsync(usuario, vida, Tipo(modulo), categoria, dados, ct);
        return resultado switch
        {
            ResultadoCategoriaConteudo.Sucesso when categoria.HasValue => NoContent(),
            ResultadoCategoriaConteudo.Sucesso => StatusCode(201, new { categoriaId = id }),
            ResultadoCategoriaConteudo.NaoEncontrada => NotFound(),
            ResultadoCategoriaConteudo.Proibida => Forbid(),
            ResultadoCategoriaConteudo.NomeEmUso => Conflict(new { codigo = "CATEGORIA_NOME_EM_USO" }),
            _ => throw new InvalidOperationException("Resultado de categoria desconhecido.")
        };
    }

    private static TipoCategoriaConteudo Tipo(string modulo) =>
        string.Equals(modulo, "historias", StringComparison.OrdinalIgnoreCase)
            ? TipoCategoriaConteudo.Historia : TipoCategoriaConteudo.Memoria;

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
