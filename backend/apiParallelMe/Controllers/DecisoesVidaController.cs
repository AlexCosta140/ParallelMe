using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api")]
public sealed class DecisoesVidaController(IDecisoesVida decisoes) : ControllerBase
{
    [HttpGet("vidas/{vidaId:guid}/bifurcacoes")]
    public async Task<IActionResult> Bifurcacoes(Guid vidaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await decisoes.ListarBifurcacoesAsync(usuario, vidaId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("vidas/{vidaId:guid}/bifurcacoes/{id:guid}")]
    public async Task<IActionResult> ObterBifurcacao(Guid vidaId, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var item = await decisoes.ObterBifurcacaoAsync(usuario, vidaId, id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpPost("vidas/{vidaId:guid}/bifurcacoes")]
    public async Task<IActionResult> CriarBifurcacao(Guid vidaId, BifurcacaoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (resultado, id) = await decisoes.CriarBifurcacaoAsync(usuario, vidaId, dados, ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(ObterBifurcacao), new { vidaId, id }, new { bifurcacaoId = id })
            : Responder(resultado);
    }

    [HttpGet("vidas/{vidaId:guid}/bifurcacoes/{id:guid}/alternativas")]
    public async Task<IActionResult> Alternativas(Guid vidaId, Guid id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var itens = await decisoes.ListarAlternativasAsync(usuario, vidaId, id, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("vidas/{vidaId:guid}/bifurcacoes/{id:guid}/alternativas/{alternativaId:guid}")]
    public async Task<IActionResult> ObterAlternativa(Guid vidaId, Guid id, Guid alternativaId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var item = await decisoes.ObterAlternativaAsync(usuario, vidaId, id, alternativaId, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpPost("vidas/{vidaId:guid}/bifurcacoes/{id:guid}/alternativas")]
    public async Task<IActionResult> AdicionarAlternativa(Guid vidaId, Guid id, AlternativaRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (resultado, alternativaId) = await decisoes.AdicionarAlternativaAsync(usuario, vidaId, id, dados, ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(ObterAlternativa), new { vidaId, id, alternativaId }, new { alternativaId })
            : Responder(resultado);
    }

    [HttpGet("missoes")]
    public async Task<IActionResult> Missoes([Range(1, 4)] byte? status, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default, [RegularExpression("^(VENCIDO|PROXIMOS_7_DIAS)$")] string? filtroPrazo = null,
        DateTimeOffset? conclusaoDe = null, DateTimeOffset? conclusaoAntesDe = null)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        if (conclusaoDe.HasValue != conclusaoAntesDe.HasValue ||
            (conclusaoDe is { } de && conclusaoAntesDe is { } ate &&
            (ate <= de || ate - de > TimeSpan.FromDays(366) || filtroPrazo is not null)))
            return BadRequest(new { codigo = "MISSAO_PERIODO_INVALIDO" });

        return Ok(await decisoes.ListarMissoesAsync(usuario, status, pagina, ct, filtroPrazo,
            conclusaoDe?.UtcDateTime, conclusaoAntesDe?.UtcDateTime));
    }

    [HttpGet("missoes/{id:guid}")]
    public async Task<IActionResult> ObterMissao(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var item = await decisoes.ObterMissaoAsync(usuario, id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpPost("missoes")]
    public async Task<IActionResult> CriarMissao(MissaoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var (resultado, id) = await decisoes.CriarMissaoAsync(usuario, dados, ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(ObterMissao), new { id }, new { missaoId = id })
            : Responder(resultado);
    }

    [HttpPatch("missoes/{id:guid}/status")]
    public async Task<IActionResult> AlterarStatus(Guid id, AlterarStatusMissaoRequest dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await decisoes.AlterarStatusMissaoAsync(usuario, id, dados, ct))
            : Unauthorized();

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        ResultadoDecisao.Proibido => Forbid(),
        ResultadoDecisao.Conflito => Conflict(new { codigo = "MISSAO_VERSAO_DESATUALIZADA" }),
        ResultadoDecisao.TransicaoInvalida => Conflict(new { codigo = "MISSAO_TRANSICAO_INVALIDA" }),
        _ => throw new InvalidOperationException("Resultado de decisão desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
