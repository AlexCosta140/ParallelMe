using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Infrastructure.Repositories.IA;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/avatares")]
public sealed class AvataresPrivadosController(AvataresPrivados avatares) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("GeracaoConversa")]
    public async Task<IActionResult> Criar(Guid vidaId, CriarAvatar dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.OperacaoId == Guid.Empty || !dados.AutorizaUsoDaFoto)
            return BadRequest(new { codigo = "AVATAR_OPERACAO_E_CONSENTIMENTO_OBRIGATORIOS" });
        var (resultado, avatar) = await avatares.GerarAsync(usuario, vidaId, dados.OperacaoId, dados.Estilo, ct);
        return resultado switch
        {
            ResultadoGeracaoConversa.Sucesso => CreatedAtAction(nameof(Obter), new { vidaId, id = dados.OperacaoId }, avatar),
            ResultadoGeracaoConversa.Processando => AcceptedAtAction(nameof(Obter), new { vidaId, id = dados.OperacaoId }, avatar),
            ResultadoGeracaoConversa.NaoEncontrada => NotFound(),
            ResultadoGeracaoConversa.Proibida => Forbid(),
            ResultadoGeracaoConversa.SaldoInsuficiente => StatusCode(402, new { codigo = "CREDITOS_IA_INSUFICIENTES" }),
            ResultadoGeracaoConversa.Indisponivel => StatusCode(503, new { codigo = "AVATAR_PROVEDOR_INDISPONIVEL" }),
            ResultadoGeracaoConversa.Falhou => StatusCode(502, new { codigo = "AVATAR_GERACAO_FALHOU", avatar }),
            _ => Conflict(new { codigo = "AVATAR_ESTADO_FOTO_OU_LIMITE_INCOMPATIVEL" })
        };
    }

    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var itens = await avatares.ListarAsync(usuario, vidaId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpGet("opcoes")]
    public async Task<IActionResult> Opcoes(Guid vidaId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var opcoes = await avatares.OpcoesAsync(usuario, vidaId, ct);
        return opcoes is null ? NotFound() : Ok(opcoes);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid vidaId, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var dados = await avatares.LerAsync(usuario, vidaId, id, ct);
        if (dados is null)
            return NotFound();
        return dados.Imagem is null ? Ok(dados.Avatar) : File(dados.Imagem, "image/png");
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Descartar(Guid vidaId, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await avatares.DescartarAsync(usuario, vidaId, id, ct) ? NoContent() : NotFound();
    }

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CriarAvatar(Guid OperacaoId,
        [Required, RegularExpression("ILUSTRACAO|AQUARELA|QUADRINHOS")] string Estilo, bool AutorizaUsoDaFoto);
}
