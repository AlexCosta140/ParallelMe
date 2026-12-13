using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[Route("api/vidas/{vidaId:guid}/historias")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HistoriasController(IHistoriaRepository historias) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, [StringLength(120)] string? busca,
        Guid? categoria, DateOnly? de, DateOnly? ate, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        if (de > ate)
            return BadRequest(new { codigo = "HISTORIA_PERIODO_INVALIDO" });

        var itens = await historias.ListarAsync(usuario, vidaId, new(busca?.Trim(), categoria, de, ate), pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("{historiaId:guid}")]
    public async Task<IActionResult> Obter(Guid vidaId, Guid historiaId, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        var historia = await historias.ObterAsync(usuario, vidaId, historiaId, ct);
        return historia is null ? NotFound() : Ok(historia);
    }

    [HttpGet("{historiaId:guid}/historico")]
    public async Task<IActionResult> Historico(Guid vidaId, Guid historiaId,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var versoes = await historias.HistoricoAsync(usuario, vidaId, historiaId, pagina, ct);
        return versoes is null ? NotFound() : Ok(versoes);
    }

    [HttpPost]
    public Task<IActionResult> Criar(Guid vidaId, HistoriaRequest dados, CancellationToken ct)
        => Gravar(vidaId, null, dados, ct);

    [HttpPut("{historiaId:guid}")]
    public Task<IActionResult> Editar(Guid vidaId, Guid historiaId, HistoriaRequest dados, CancellationToken ct)
        => Gravar(vidaId, historiaId, dados, ct);

    private async Task<IActionResult> Gravar(Guid vidaId, Guid? historiaId, HistoriaRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        if (historiaId.HasValue && dados.VersaoRegistro is null)
            return BadRequest(new { codigo = "HISTORIA_VERSAO_OBRIGATORIA" });

        var (resultado, id) = await historias.GravarAsync(usuario, vidaId, historiaId, dados, ct);
        return resultado switch
        {
            ResultadoGravacaoHistoria.Sucesso when historiaId.HasValue => NoContent(),
            ResultadoGravacaoHistoria.Sucesso => CreatedAtAction(nameof(Obter), new { vidaId, historiaId = id },
                new { historiaId = id }),
            ResultadoGravacaoHistoria.NaoEncontrada => NotFound(),
            ResultadoGravacaoHistoria.Proibida => Forbid(),
            ResultadoGravacaoHistoria.CategoriaInvalida => BadRequest(new { codigo = "HISTORIA_CATEGORIA_INVALIDA" }),
            ResultadoGravacaoHistoria.Conflito => Conflict(new { codigo = "HISTORIA_VERSAO_DESATUALIZADA" }),
            _ => throw new InvalidOperationException("Resultado de gravação desconhecido.")
        };
    }

    private bool IdentificarUsuario(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
