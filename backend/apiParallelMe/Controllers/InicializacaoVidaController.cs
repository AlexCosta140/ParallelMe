using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/inicio")]
public sealed class InicializacaoVidaController(IVidaService vidas, ICategoriasConteudo categorias) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ResumoInicialVida>> Obter(Guid vidaId, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();

        var vida = await vidas.ObterAsync(usuario, vidaId, ct);
        if (vida is null)
            return NotFound();

        if (vida.StatusVida != (byte)StatusVidaEnum.Ativa)
            return new ResumoInicialVida(vida, null, null);

        var historias = await categorias.ListarAsync(usuario, vidaId, TipoCategoriaConteudo.Historia, false, 1, ct);
        var memorias = await categorias.ListarAsync(usuario, vidaId, TipoCategoriaConteudo.Memoria, false, 1, ct);
        if (historias is null || memorias is null)
            return NotFound();

        return new ResumoInicialVida(vida, historias, memorias);
    }

    public sealed record ResumoInicialVida(VidaResponse Vida,
        IReadOnlyList<CategoriaConteudo>? PrimeiraPaginaCategoriasHistorias,
        IReadOnlyList<CategoriaConteudo>? PrimeiraPaginaCategoriasMemorias);
}
