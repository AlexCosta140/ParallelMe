using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Infrastructure.Repositories.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("LeituraInicializacaoPublica")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/status")]
public sealed class StatusPublicoController(ComponentesStatus componentes, IncidentesPublicos incidentes,
    AvisosManutencao manutencoes) : ControllerBase
{
    [HttpGet("visao-geral")]
    public async Task<ActionResult<VisaoGeralStatus>> Obter(CancellationToken ct)
    {
        var resumo = await incidentes.ResumoAsync(ct);
        var ativos = await incidentes.PublicadosAsync(false, 1, ct);
        var estados = await componentes.PublicosAsync(1, ct);
        var avisos = await manutencoes.PublicosAsync(ct);
        return new VisaoGeralStatus(resumo, ativos, estados, avisos);
    }

    public sealed record VisaoGeralStatus(ResumoIncidentes ResumoIncidentes,
        IReadOnlyList<IncidentePublico> PrimeiraPaginaIncidentesAtivos,
        IReadOnlyList<ComponentePublico> PrimeiraPaginaComponentes,
        IReadOnlyList<AvisoManutencaoPublico> Manutencoes);
}
