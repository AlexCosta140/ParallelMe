using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte/artigos")]
public sealed class EditorialSuporteController(IEditorialSuporte editorial) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([RegularExpression("^(RASCUNHO|PUBLICADO|ARQUIVADO)$")] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var itens = await editorial.ListarAsync(operador, status, pagina, ct);
        return itens is null ? Forbid() : Ok(itens);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (resultado, artigo) = await editorial.ObterAsync(operador, id, ct);
        return resultado == ResultadoEditorial.Sucesso ? Ok(artigo) : Responder(resultado);
    }

    [HttpGet("{id:guid}/historico")]
    public async Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (resultado, revisoes) = await editorial.HistoricoAsync(operador, id, pagina, ct);
        return resultado == ResultadoEditorial.Sucesso ? Ok(revisoes) : Responder(resultado);
    }

    [HttpPost]
    public async Task<IActionResult> Criar(CriarArtigoAjudaRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (resultado, id) = await editorial.CriarAsync(operador, dados, ct);
        return resultado == ResultadoEditorial.Sucesso
            ? CreatedAtAction(nameof(Obter), new { id }, new { artigoId = id })
            : Responder(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarArtigoAjudaRequest dados, CancellationToken ct)
        => Identificar(out var operador) ? Responder(await editorial.EditarAsync(operador, id, dados, ct)) : Unauthorized();

    [HttpPut("{id:guid}/publicacao")]
    public async Task<IActionResult> Publicacao(Guid id, PublicacaoAjudaRequest dados, CancellationToken ct)
        => Identificar(out var operador)
            ? Responder(await editorial.AlterarPublicacaoAsync(operador, id, dados, ct)) : Unauthorized();

    private IActionResult Responder(ResultadoEditorial resultado) => resultado switch
    {
        ResultadoEditorial.Sucesso => NoContent(),
        ResultadoEditorial.NaoEncontrado => NotFound(),
        ResultadoEditorial.Proibido => Forbid(),
        ResultadoEditorial.Conflito => Conflict(new { codigo = "ARTIGO_SLUG_OU_VERSAO_EM_CONFLITO" }),
        ResultadoEditorial.CategoriaInvalida => BadRequest(new { codigo = "ARTIGO_CATEGORIA_INVALIDA" }),
        ResultadoEditorial.TransicaoInvalida => Conflict(new { codigo = "ARTIGO_TRANSICAO_INVALIDA" }),
        _ => throw new InvalidOperationException("Resultado editorial desconhecido.")
    };

    private bool Identificar(out Guid operador)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;
}
