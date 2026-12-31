using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[Route("api/vidas/{vidaId:guid}/memorias")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MemoriasController(IMemoriaRepository memorias) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, [StringLength(120)] string? busca,
        Guid? categoria, DateOnly? de, DateOnly? ate, [Range(1, 3)] byte? importancia, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        if (de > ate)
            return BadRequest(new { codigo = "MEMORIA_PERIODO_INVALIDO" });

        var itens = await memorias.ListarAsync(usuario, vidaId, new(busca?.Trim(), categoria, de, ate, importancia), pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("{memoriaId:guid}")]
    public async Task<IActionResult> Obter(Guid vidaId, Guid memoriaId, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        var memoria = await memorias.ObterAsync(usuario, vidaId, memoriaId, ct);
        return memoria is null ? NotFound() : Ok(memoria);
    }

    [HttpGet("{memoriaId:guid}/historico")]
    public async Task<IActionResult> Historico(Guid vidaId, Guid memoriaId,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var versoes = await memorias.HistoricoAsync(usuario, vidaId, memoriaId, pagina, ct);
        return versoes is null ? NotFound() : Ok(versoes);
    }

    [HttpPost]
    public Task<IActionResult> Criar(Guid vidaId, MemoriaRequest dados, CancellationToken ct)
        => Gravar(vidaId, null, dados, ct);

    [HttpPut("{memoriaId:guid}")]
    public Task<IActionResult> Editar(Guid vidaId, Guid memoriaId, MemoriaRequest dados, CancellationToken ct)
        => Gravar(vidaId, memoriaId, dados, ct);

    [HttpGet("sugestoes")]
    public async Task<IActionResult> Sugestoes(Guid vidaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var result = await memorias.ListarSugestoesAsync(usuario, vidaId, pagina, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("sugestoes/{sugestaoId:guid}/decisao")]
    public async Task<IActionResult> DecidirSugestao(Guid vidaId, Guid sugestaoId,
        DecisaoSugestaoMemoriaRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        if (dados.Aprovar == true && dados.Classificacao is null)
            return BadRequest(new { codigo = "MEMORIA_CLASSIFICACAO_OBRIGATORIA" });

        var (resultado, id) = await memorias.DecidirSugestaoAsync(usuario, vidaId, sugestaoId, dados, ct);
        return resultado switch
        {
            ResultadoGravacaoMemoria.Sucesso when id == Guid.Empty => NoContent(),
            ResultadoGravacaoMemoria.Sucesso => CreatedAtAction(nameof(Obter), new { vidaId, memoriaId = id },
                new { memoriaId = id }),
            ResultadoGravacaoMemoria.NaoEncontrada => NotFound(),
            _ => Conflict()
        };
    }

    private async Task<IActionResult> Gravar(Guid vidaId, Guid? memoriaId, MemoriaRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        if (memoriaId.HasValue && dados.VersaoRegistro is null)
            return BadRequest(new { codigo = "MEMORIA_VERSAO_OBRIGATORIA" });

        var (resultado, id) = await memorias.GravarAsync(usuario, vidaId, memoriaId, dados, ct);
        return resultado switch
        {
            ResultadoGravacaoMemoria.Sucesso when memoriaId.HasValue => NoContent(),
            ResultadoGravacaoMemoria.Sucesso => CreatedAtAction(nameof(Obter), new { vidaId, memoriaId = id },
                new { memoriaId = id }),
            ResultadoGravacaoMemoria.NaoEncontrada => NotFound(),
            ResultadoGravacaoMemoria.Proibida => Forbid(),
            ResultadoGravacaoMemoria.CategoriaInvalida => BadRequest(new { codigo = "MEMORIA_CATEGORIA_INVALIDA" }),
            ResultadoGravacaoMemoria.Conflito => Conflict(new { codigo = "MEMORIA_VERSAO_DESATUALIZADA" }),
            _ => throw new InvalidOperationException("Resultado de gravação desconhecido.")
        };
    }

    private bool IdentificarUsuario(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
