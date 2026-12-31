using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vida:guid}")]
public sealed class RevisoesConteudoController(IHistoriaRepository historias, IMemoriaRepository memorias) : ControllerBase
{
    [HttpGet("historias/{id:guid}/historico/{versao:int:min(1)}")]
    public Task<IActionResult> VersaoHistoria(Guid vida, Guid id, int versao, CancellationToken ct) =>
        LerAsync(u => historias.ObterVersaoAsync(u, vida, id, versao, ct));

    [HttpGet("memorias/{id:guid}/historico/{versao:int:min(1)}")]
    public Task<IActionResult> VersaoMemoria(Guid vida, Guid id, int versao, CancellationToken ct) =>
        LerAsync(u => memorias.ObterVersaoAsync(u, vida, id, versao, ct));

    [HttpGet("historias/{id:guid}/historico/{versao:int:min(1)}/comparacao")]
    public Task<IActionResult> CompararHistoria(Guid vida, Guid id, int versao, CancellationToken ct) =>
        LerAsync(async u =>
        {
            var anterior = await historias.ObterVersaoAsync(u, vida, id, versao, ct);
            var atual = anterior is null ? null : await historias.ObterAsync(u, vida, id, ct);
            return atual is null || anterior is null ? null : new
            {
                anterior,
                atual,
                camposAlterados = Alterados(
                    ("titulo", anterior.Titulo != atual.Titulo),
                    ("conteudo", anterior.Conteudo != atual.Conteudo),
                    ("categoriaHistoriaId", anterior.CategoriaHistoriaId != atual.CategoriaHistoriaId),
                    ("dataAcontecimento", anterior.DataAcontecimento != atual.DataAcontecimento),
                    ("visibilidade", anterior.Visibilidade != atual.Visibilidade),
                    ("classificacao", anterior.Classificacao != atual.Classificacao))
            };
        });

    [HttpGet("memorias/{id:guid}/historico/{versao:int:min(1)}/comparacao")]
    public Task<IActionResult> CompararMemoria(Guid vida, Guid id, int versao, CancellationToken ct) =>
        LerAsync(async u =>
        {
            var anterior = await memorias.ObterVersaoAsync(u, vida, id, versao, ct);
            var atual = anterior is null ? null : await memorias.ObterAsync(u, vida, id, ct);
            return atual is null || anterior is null ? null : new
            {
                anterior,
                atual,
                camposAlterados = Alterados(
                    ("titulo", anterior.Titulo != atual.Titulo),
                    ("conteudo", anterior.Conteudo != atual.Conteudo),
                    ("categoriaId", anterior.CategoriaId != atual.CategoriaId),
                    ("importancia", anterior.Importancia != atual.Importancia),
                    ("visibilidade", anterior.Visibilidade != atual.Visibilidade),
                    ("classificacao", anterior.Classificacao != atual.Classificacao))
            };
        });

    [HttpPost("historias/{id:guid}/historico/{versao:int:min(1)}/restauracao")]
    public async Task<IActionResult> RestaurarHistoria(Guid vida, Guid id, int versao, RestaurarRevisao dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var anterior = await historias.ObterVersaoAsync(usuario, vida, id, versao, ct);
        var atual = anterior is null ? null : await historias.ObterAsync(usuario, vida, id, ct);
        if (atual is null || anterior is null)
            return NotFound();

        var (resultado, _) = await historias.GravarAsync(usuario, vida, id, new HistoriaRequest
        {
            Titulo = anterior.Titulo, Conteudo = anterior.Conteudo, CategoriaHistoriaId = anterior.CategoriaHistoriaId,
            DataAcontecimento = anterior.DataAcontecimento, Privada = anterior.Visibilidade == 2 || atual.Visibilidade == 2,
            Classificacao = anterior.Classificacao ?? atual.Classificacao ?? 1, VersaoRegistro = dados.VersaoRegistro
        }, ct);
        return resultado switch
        {
            ResultadoGravacaoHistoria.Sucesso => NoContent(),
            ResultadoGravacaoHistoria.NaoEncontrada => NotFound(),
            ResultadoGravacaoHistoria.Proibida => Forbid(),
            _ => Conflict(new { codigo = "HISTORIA_RESTAURACAO_INCOMPATIVEL" })
        };
    }

    [HttpPost("memorias/{id:guid}/historico/{versao:int:min(1)}/restauracao")]
    public async Task<IActionResult> RestaurarMemoria(Guid vida, Guid id, int versao, RestaurarRevisao dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var anterior = await memorias.ObterVersaoAsync(usuario, vida, id, versao, ct);
        var atual = anterior is null ? null : await memorias.ObterAsync(usuario, vida, id, ct);
        if (atual is null || anterior is null)
            return NotFound();

        var (resultado, _) = await memorias.GravarAsync(usuario, vida, id, new MemoriaRequest
        {
            Titulo = anterior.Titulo, Conteudo = anterior.Conteudo, CategoriaId = anterior.CategoriaId,
            Importancia = anterior.Importancia, Privada = anterior.Visibilidade == 2 || atual.Visibilidade == 2,
            Classificacao = anterior.Classificacao ?? atual.Classificacao ?? 1, VersaoRegistro = dados.VersaoRegistro
        }, ct);
        return resultado switch
        {
            ResultadoGravacaoMemoria.Sucesso => NoContent(),
            ResultadoGravacaoMemoria.NaoEncontrada => NotFound(),
            ResultadoGravacaoMemoria.Proibida => Forbid(),
            _ => Conflict(new { codigo = "MEMORIA_RESTAURACAO_INCOMPATIVEL" })
        };
    }

    private async Task<IActionResult> LerAsync<T>(Func<Guid, Task<T>> ler)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await ler(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private static IEnumerable<string> Alterados(params (string Nome, bool Alterado)[] campos) =>
        campos.Where(c => c.Alterado).Select(c => c.Nome);

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record RestaurarRevisao([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
}
