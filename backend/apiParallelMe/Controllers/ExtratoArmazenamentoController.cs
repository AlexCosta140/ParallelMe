using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/comercial/armazenamento")]
public sealed class ExtratoArmazenamentoController(IExtratoArmazenamento extrato) : ControllerBase
{
    [HttpGet("ciclos")]
    public Task<IActionResult> Ciclos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => extrato.CiclosAsync(u, pagina, ct));

    [HttpGet("ciclos/{id:long:min(1)}")]
    public Task<IActionResult> Ciclo(long id, CancellationToken ct) => Consultar(u => extrato.CicloAsync(u, id, ct));

    [HttpGet("movimentos")]
    public Task<IActionResult> Movimentos(DateOnly? de, DateOnly? ate, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (de > ate)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "ARMAZENAMENTO_PERIODO_INVALIDO" }));

        var inicio = de?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var fim = ate is DateOnly ultimo && ultimo < DateOnly.MaxValue
            ? ultimo.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : (DateTime?)null;
        return Consultar(u => extrato.MovimentosAsync(u, inicio, fim, pagina, ct));
    }

    [HttpGet("movimentos/{id:long:min(1)}")]
    public Task<IActionResult> Movimento(long id, CancellationToken ct) => Consultar(u => extrato.MovimentoAsync(u, id, ct));

    [HttpGet("consumo/midias")]
    public Task<IActionResult> Consumo(CancellationToken ct) => Consultar(u => extrato.ConsumoPorMidiaAsync(u, ct));

    [HttpGet("alertas")]
    public Task<IActionResult> Alertas([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => extrato.AlertasAsync(u, pagina, ct));

    private async Task<IActionResult> Consultar<T>(Func<Guid, Task<T>> consulta)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var usuario) || usuario == Guid.Empty)
            return Unauthorized();
        var resultado = await consulta(usuario);
        return resultado is null ? NotFound() : Ok(resultado);
    }
}
