using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial")]
public sealed class AdicionaisContratadosController(AdicionaisContratados adicionais) : ControllerBase
{
    private const string Estados = "PENDENTE|ATIVA|CANCELAMENTO_AGENDADO|CANCELADA|SUSPENSA";

    [HttpGet("vidas-adicionais/contratos")]
    public Task<IActionResult> Vidas([RegularExpression(Estados)] string? status, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) =>
        Consultar(usuario => adicionais.VidasAsync(usuario, status, pagina, ct));

    [HttpGet("vidas-adicionais/contratos/{id:guid}")]
    public Task<IActionResult> Vida(Guid id, CancellationToken ct) =>
        Consultar(usuario => adicionais.VidaAsync(usuario, id, ct));

    [HttpGet("armazenamento/contratos")]
    public Task<IActionResult> Espacos([RegularExpression(Estados + "|EXPIRADA")] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        Consultar(usuario => adicionais.EspacosAsync(usuario, status, pagina, ct));

    [HttpGet("armazenamento/contratos/{id:long:min(1)}")]
    public Task<IActionResult> Espaco(long id, CancellationToken ct) =>
        Consultar(usuario => adicionais.EspacoAsync(usuario, id, ct));

    private async Task<IActionResult> Consultar<T>(Func<Guid, Task<T>> consultar)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var dados = await consultar(usuario);
        return dados is null ? NotFound() : Ok(dados);
    }
}
