using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/expurgos")]
public sealed class ExpurgoVidasController(ExpurgoVidas expurgos) : ControllerBase
{
    [HttpGet("pendentes/{id:guid}")]
    public Task<IActionResult> Pendente(Guid id, CancellationToken ct)
        => TitularAsync(u => expurgos.PendenteAsync(id, u, ct));

    [HttpGet("comprovantes")]
    public Task<IActionResult> Comprovantes([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => TitularAsync(async u => await expurgos.ComprovantesAsync(u, pagina, ct));

    [HttpGet("comprovantes/{id:guid}")]
    public Task<IActionResult> Comprovante(Guid id, CancellationToken ct)
        => TitularAsync(u => expurgos.ComprovanteAsync(u, id, ct));

    [HttpGet("/api/admin/privacidade/expurgos-vidas/fila")]
    public Task<IActionResult> Fila([RegularExpression("EM_RECUPERACAO|APTO|GERACAO_EM_PROCESSAMENTO|ARQUIVO_REQUER_REVISAO")] string? estado,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => OperadorAsync(async () => await expurgos.FilaAsync(estado, pagina, ct), ct);

    [HttpGet("/api/admin/privacidade/expurgos-vidas/fila/{id:guid}")]
    public Task<IActionResult> Item(Guid id, CancellationToken ct)
        => OperadorAsync(() => expurgos.PendenteAsync(id, null, ct), ct);

    [HttpGet("/api/admin/privacidade/expurgos-vidas/impedimentos")]
    public Task<IActionResult> Impedimentos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => OperadorAsync(async () => await expurgos.ImpedimentosAsync(pagina, ct), ct);

    [HttpGet("/api/admin/privacidade/expurgos-vidas/resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => OperadorAsync(async () => await expurgos.ResumoAsync(ct), ct);

    [HttpGet("/api/admin/privacidade/expurgos-vidas/comprovantes")]
    public Task<IActionResult> Registros([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => OperadorAsync(async () => await expurgos.RegistrosAsync(pagina, ct), ct);

    [HttpGet("/api/admin/privacidade/expurgos-vidas/comprovantes/{id:guid}")]
    public Task<IActionResult> Registro(Guid id, CancellationToken ct)
        => OperadorAsync(() => expurgos.RegistroAsync(id, ct), ct);

    [HttpPost("/api/admin/privacidade/expurgos-vidas/fila/{id:guid}/processamento")]
    public async Task<IActionResult> Processar(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var resultado = await expurgos.ProcessarAsync(id, operador, ct);
        return resultado switch
        {
            "PROIBIDO" => Forbid(),
            "AUSENTE" => NotFound(),
            "CONCLUIDO" => Ok(await expurgos.RegistroAsync(id, ct)),
            _ => Conflict(new { codigo = resultado })
        };
    }

    private async Task<IActionResult> TitularAsync<T>(Func<Guid, Task<T?>> acao) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resultado = await acao(usuario);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    private async Task<IActionResult> OperadorAsync<T>(Func<Task<T?>> acao, CancellationToken ct) where T : class
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (!await expurgos.PodeConsultarAsync(usuario, ct))
            return Forbid();
        var resultado = await acao();
        return resultado is null ? NotFound() : Ok(resultado);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
