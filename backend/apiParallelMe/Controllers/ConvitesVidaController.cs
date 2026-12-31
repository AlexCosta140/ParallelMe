using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas")]
public sealed class ConvitesVidaController(IConviteVidaRepository convites) : ControllerBase
{
    [HttpGet("{vidaId:guid}/convites")]
    public async Task<IActionResult> Listar(Guid vidaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        var itens = await convites.ListarAsync(usuario, vidaId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpPost("{vidaId:guid}/convites")]
    [EnableRateLimiting("LoginUsuario")]
    public async Task<IActionResult> Criar(Guid vidaId, CriarConviteRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var (status, id) = await convites.CriarAsync(usuario, vidaId, dados, ct);
        return status switch
        {
            StatusOperacaoConvite.Sucesso => Accepted(new { conviteId = id }),
            StatusOperacaoConvite.Limite => Conflict(new { codigo = "CONVITES_LIMITE_ATINGIDO" }),
            StatusOperacaoConvite.Aguarde => StatusCode(429, new { codigo = "CONVITE_AGUARDAR_REENVIO" }),
            _ => Resultado(status)
        };
    }

    [HttpDelete("{vidaId:guid}/convites/{conviteId:guid}")]
    public async Task<IActionResult> Revogar(Guid vidaId, Guid conviteId, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        return Resultado(await convites.RevogarAsync(usuario, vidaId, conviteId, ct));
    }

    [HttpPost("convites/responder")]
    [EnableRateLimiting("LoginUsuario")]
    public async Task<IActionResult> Responder(ResponderConviteRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        return Resultado(await convites.ResponderAsync(usuario, dados.Token, dados.Aceitar == true, ct));
    }

    private IActionResult Resultado(StatusOperacaoConvite status) => status switch
    {
        StatusOperacaoConvite.Sucesso => NoContent(),
        StatusOperacaoConvite.NaoEncontrado => NotFound(),
        StatusOperacaoConvite.Conflito => Conflict(new { codigo = "CONVITE_PARTICIPACAO_EXISTENTE" }),
        _ => throw new InvalidOperationException("Resultado de convite desconhecido.")
    };

    private bool IdentificarUsuario(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
