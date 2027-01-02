using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.IA;
using ParallelMe.Application.Services.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/pesquisa")]
public sealed class PesquisaVidaController(IConversasVida pesquisa, PesquisaHistoricoVida historico,
    TimeProvider relogio) : ControllerBase
{
    [HttpPost("linguagem-natural")]
    [EnableRateLimiting("PesquisaHistoricoVida")]
    public async Task<IActionResult> Perguntar(Guid vidaId, PerguntaHistorico entrada, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        var agora = relogio.GetUtcNow();
        var hojeUtc = DateOnly.FromDateTime(agora.UtcDateTime);
        var hoje = entrada.HojeLocal is { } local && Math.Abs(local.DayNumber - hojeUtc.DayNumber) <= 1
            ? local : DateOnly.FromDateTime(agora.UtcDateTime.AddHours(-3));
        if (InterpretadorPesquisaVida.Interpretar(entrada.Pergunta, hoje) is not { } consulta)
            return BadRequest(new { mensagem = "Inclua um assunto ou um período válido. Exemplo: O que registrei sobre viagens em 2024?" });

        var resultado = await historico.BuscarAsync(usuario, vidaId, consulta, entrada.Pagina, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpGet("resumo")]
    public async Task<IActionResult> Resumo(Guid vidaId, [FromQuery] Filtros filtros, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var termo = filtros.Termo.Trim();
        if (termo.Length < 2 || filtros.De > filtros.Ate)
            return BadRequest(new { codigo = "PESQUISA_FILTROS_INVALIDOS" });
        var resultado = await pesquisa.ResumirPesquisaAsync(usuario, vidaId, termo, filtros.Categoria, filtros.De,
            filtros.Ate, ct, filtros.Visibilidade);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpGet("historias")]
    public Task<IActionResult> Historias(Guid vidaId, [FromQuery] Filtros filtros, CancellationToken ct)
        => Buscar(vidaId, filtros, "historia", ct);

    [HttpGet("memorias")]
    public Task<IActionResult> Memorias(Guid vidaId, [FromQuery] Filtros filtros, CancellationToken ct)
        => Buscar(vidaId, filtros, "memoria", ct);

    [HttpGet("conversas")]
    public Task<IActionResult> Conversas(Guid vidaId, [FromQuery] Filtros filtros, CancellationToken ct)
        => Buscar(vidaId, filtros, "conversa", ct);

    [HttpGet("conversas/{conversaId:guid}")]
    public async Task<IActionResult> LocalizarConversa(Guid vidaId, Guid conversaId, Guid? compartilhamentoId,
        [Required, StringLength(120, MinimumLength = 2)] string termo, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        termo = termo.Trim();
        if (termo.Length < 2)
            return BadRequest(new { codigo = "PESQUISA_FILTROS_INVALIDOS" });

        var resultado = await pesquisa.LocalizarNaConversaAsync(usuario, vidaId, conversaId, compartilhamentoId,
            termo, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    private async Task<IActionResult> Buscar(Guid vida, Filtros filtros, string tipo, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var termo = filtros.Termo.Trim();
        if (termo.Length < 2 || filtros.De > filtros.Ate)
            return BadRequest(new { codigo = "PESQUISA_FILTROS_INVALIDOS" });
        var resultado = await pesquisa.PesquisarAsync(usuario, vida, termo, filtros.Categoria,
            filtros.De, filtros.Ate, filtros.Pagina, ct, tipo, filtros.Visibilidade);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public sealed record PerguntaHistorico(
        [Required, StringLength(280, MinimumLength = 2)] string Pergunta,
        DateOnly? HojeLocal,
        [Range(1, 10000)] int Pagina = 1);

    public sealed class Filtros
    {
        [Required, StringLength(120, MinimumLength = 2)]
        public string Termo { get; init; } = "";
        public DateOnly? De { get; init; }
        public DateOnly? Ate { get; init; }
        public Guid? Categoria { get; init; }
        [Range(1, 2)] public byte? Visibilidade { get; init; }
        [Range(1, 10000)]
        public int Pagina { get; init; } = 1;
    }
}
