using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using apiParallelMe.Services;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Infrastructure.Repositories.IA;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/sugestoes-ia")]
public sealed class SugestoesVidaController(GeracaoConversas geracao) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("GeracaoConversa")]
    public async Task<IActionResult> Gerar(SugerirVidaRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.OperacaoId == Guid.Empty)
            return BadRequest(new { codigo = "SUGESTAO_VIDA_OPERACAO_OBRIGATORIA" });
        var modo = await HttpContext.RequestServices.GetRequiredService<ModoConversa>().ObterAsync(ct);
        if (dados.SomenteSimulacao && !modo.Simulacao)
            return StatusCode(503, new { codigo = "IA_SIMULACAO_LOCAL_DESATIVADA" });
        if (modo.ControladoPeloPainel && modo.Codigo == ModoConversa.Indisponivel)
            return StatusCode(503, new { codigo = "IA_INDISPONIVEL" });
        var (estado, sugestao) = await geracao.SugerirVidaAsync(usuario, dados.OperacaoId, dados.Cenario.Trim(), ct);
        return estado switch
        {
            ResultadoGeracaoConversa.Sucesso => Ok(sugestao),
            ResultadoGeracaoConversa.Processando => AcceptedAtAction(nameof(Obter), new { id = dados.OperacaoId }, sugestao),
            ResultadoGeracaoConversa.NaoEncontrada => NotFound(),
            ResultadoGeracaoConversa.Indisponivel => StatusCode(503, new { codigo = "IA_INDISPONIVEL" }),
            ResultadoGeracaoConversa.SaldoInsuficiente => StatusCode(402, new { codigo = "CREDITOS_IA_INSUFICIENTES" }),
            ResultadoGeracaoConversa.Falhou => StatusCode(502, new { codigo = "GERACAO_IA_FALHOU", sugestao }),
            _ => Conflict(new { codigo = "SUGESTAO_VIDA_ESTADO_INCOMPATIVEL" })
        };
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var sugestao = await geracao.ConsultarSugestaoVidaAsync(usuario, id, ct);
        return sugestao is null ? NotFound() : Ok(sugestao);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Descartar(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await geracao.DescartarSugestaoVidaAsync(usuario, id, ct) == ResultadoGeracaoConversa.NaoEncontrada ? NotFound() : NoContent();
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record SugerirVidaRequest(Guid OperacaoId,
        [Required, StringLength(1200, MinimumLength = 3)] string Cenario, bool SomenteSimulacao = false);
}
