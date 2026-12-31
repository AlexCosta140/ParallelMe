using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte/indicadores")]
public sealed class IndicadoresAtendimentoController(IndicadoresAtendimento indicadores) : ControllerBase
{
    [HttpGet("volume-diario")]
    public Task<IActionResult> Volume([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.VolumeAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("demanda-por-hora")]
    public Task<IActionResult> DemandaHora([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.DemandaHoraAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("demanda-por-origem")]
    public Task<IActionResult> DemandaOrigem([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.DemandaOrigemAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("atividade-mensagens")]
    public Task<IActionResult> Mensagens([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.MensagensAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("tempo-primeira-resposta")]
    public Task<IActionResult> TempoResposta([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.TempoAsync(de, ate, filtros.Categoria, false, ct), ct);

    [HttpGet("tempo-resolucao")]
    public Task<IActionResult> TempoResolucao([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.TempoAsync(de, ate, filtros.Categoria, true, ct), ct);

    [HttpGet("reaberturas-por-categoria")]
    public Task<IActionResult> Reaberturas([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.ReaberturasAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("satisfacao-por-categoria")]
    public Task<IActionResult> Satisfacao([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.SatisfacaoAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("cumprimento-por-categoria")]
    public Task<IActionResult> Cumprimento([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.CumprimentoAsync(de, ate, filtros.Categoria, ct), ct);

    [HttpGet("idade-fila")]
    public Task<IActionResult> IdadeFila([Range(1, short.MaxValue)] short? categoria, CancellationToken ct) =>
        ConsultarAsync(() => indicadores.IdadeFilaAsync(categoria, ct), ct);

    [HttpGet("carga-por-atendente")]
    public Task<IActionResult> Carga([Range(1, short.MaxValue)] short? categoria, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) => ConsultarAsync(() => indicadores.CargaAsync(categoria, pagina, ct), ct);

    [HttpGet("atribuicoes-diarias")]
    public Task<IActionResult> Atribuicoes([FromQuery] Periodo filtros, CancellationToken ct) =>
        ConsultarPeriodoAsync(filtros, (de, ate) => indicadores.AtribuicoesAsync(de, ate, filtros.Categoria, ct), ct);

    private Task<IActionResult> ConsultarPeriodoAsync<T>(Periodo filtros, Func<DateTime, DateTime, Task<T>> consultar,
        CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var ate = filtros.Ate ?? hoje;
        var de = filtros.De ?? DateOnly.FromDayNumber(Math.Max(DateOnly.MinValue.DayNumber, ate.DayNumber - 29));
        if (ate > hoje || de > ate || ate.DayNumber - de.DayNumber >= 90)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "INDICADORES_PERIODO_INVALIDO" }));

        return ConsultarAsync(() => consultar(de.ToDateTime(TimeOnly.MinValue), ate.AddDays(1).ToDateTime(TimeOnly.MinValue)), ct);
    }

    private async Task<IActionResult> ConsultarAsync<T>(Func<Task<T>> consultar, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();
        if (!await indicadores.PermitidoAsync(operador, ct))
            return Forbid();
        return Ok(await consultar());
    }

    public sealed class Periodo
    {
        public DateOnly? De { get; init; }
        public DateOnly? Ate { get; init; }
        [Range(1, short.MaxValue)] public short? Categoria { get; init; }
    }
}
