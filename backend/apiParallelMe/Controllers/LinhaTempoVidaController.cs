using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vida:guid}/linha-tempo")]
public sealed class LinhaTempoVidaController(LinhaTempoVida linha) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Linha(Guid vida, [FromQuery] PeriodoLinhaTempo periodo,
        [RegularExpression("historia|memoria|marco")] string? tipo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        PeriodoAsync(vida, periodo, (u, de, ate) => linha.ItensAsync(u, vida, de, ate, tipo, pagina, ct), ct);

    [HttpGet("dias")]
    public Task<IActionResult> Dias(Guid vida, [FromQuery] PeriodoLinhaTempo periodo, CancellationToken ct) =>
        PeriodoAsync(vida, periodo, (u, de, ate) => linha.DiasAsync(u, vida, de, ate, ct), ct);

    [HttpGet("marcos/proximos")]
    public Task<IActionResult> Proximos(Guid vida, CancellationToken ct) =>
        LerAsync(vida, u => linha.ProximosAsync(u, vida, ct), ct);

    [HttpGet("marcos")]
    public Task<IActionResult> Marcos(Guid vida, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        LerAsync(vida, u => linha.ListarMarcosAsync(u, vida, pagina, ct), ct);

    [HttpGet("marcos/{id:guid}")]
    public Task<IActionResult> Marco(Guid vida, Guid id, CancellationToken ct) =>
        LerAsync(vida, u => linha.ObterMarcoAsync(u, vida, id, ct), ct);

    [HttpPost("marcos")]
    public async Task<IActionResult> Criar(Guid vida, NovoMarco dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var id = Guid.NewGuid();
        var resultado = await linha.CriarMarcoAsync(usuario, vida, id, dados.Titulo.Trim(), dados.Descricao?.Trim(),
            dados.DataMarco!.Value, ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(Marco), new { vida, id }, new { marcoId = id })
            : Responder(resultado);
    }

    [HttpPut("marcos/{id:guid}")]
    public async Task<IActionResult> Editar(Guid vida, Guid id, EditarMarco dados, CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await linha.EditarMarcoAsync(usuario, vida, id, dados.Versao, dados.Titulo.Trim(),
                dados.Descricao?.Trim(), dados.DataMarco!.Value, ct))
            : Unauthorized();

    [HttpDelete("marcos/{id:guid}")]
    public async Task<IActionResult> Excluir(Guid vida, Guid id, [FromQuery, Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "MARCO_VERSAO_INVALIDA" });
        return Responder(await linha.ExcluirMarcoAsync(usuario, vida, id, bytes, ct));
    }

    private Task<IActionResult> PeriodoAsync<T>(Guid vida, PeriodoLinhaTempo periodo,
        Func<Guid, DateOnly, DateOnly, Task<T>> ler, CancellationToken ct)
    {
        if (periodo.De is not { } de || periodo.Ate is not { } ate || ate < de || ate.DayNumber - de.DayNumber >= 366)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "LINHA_TEMPO_PERIODO_INVALIDO" }));
        return LerAsync(vida, u => ler(u, de, ate), ct);
    }

    private async Task<IActionResult> LerAsync<T>(Guid vida, Func<Guid, Task<T>> ler, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (!await linha.AcessivelAsync(usuario, vida, ct))
            return NotFound();
        var dados = await ler(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        _ => Conflict(new { codigo = "MARCO_LIMITE_OU_VERSAO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed class PeriodoLinhaTempo
    {
        [Required] public DateOnly? De { get; init; }
        [Required] public DateOnly? Ate { get; init; }
    }

    public sealed record NovoMarco([Required, StringLength(200)] string Titulo,
        [StringLength(2000)] string? Descricao, [Required] DateOnly? DataMarco);
    public sealed record EditarMarco([Required, StringLength(200)] string Titulo,
        [StringLength(2000)] string? Descricao, [Required] DateOnly? DataMarco,
        [Required, MinLength(8), MaxLength(8)] byte[] Versao);
}
