using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/assinaturas/{assinaturaId:guid}/upgrade")]
public sealed class CotacoesUpgradeWebController(CotacoesUpgradeWeb cotacoes) : ControllerBase
{
    [HttpGet("opcoes")]
    public async Task<IActionResult> Opcoes(Guid assinaturaId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var opcoes = await cotacoes.ListarAsync(usuario, assinaturaId, ct);
        return opcoes is null ? NotFound() : Ok(opcoes);
    }

    [HttpGet("cotacao/{planoId:guid}")]
    public async Task<IActionResult> Cotacao(Guid assinaturaId, Guid planoId, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var cotacao = await cotacoes.ObterAsync(usuario, assinaturaId, planoId, ct);
        return cotacao is null ? NotFound() : Ok(cotacao);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
