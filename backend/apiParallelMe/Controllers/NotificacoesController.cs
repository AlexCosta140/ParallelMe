using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Notificacoes;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/notificacoes")]
public sealed class NotificacoesController(INotificacoesUsuario notificacoes) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1,
        bool somenteNaoLidas = false, bool arquivadas = false, CancellationToken ct = default)
        => Identificar(out var usuario)
            ? Ok(await notificacoes.ListarAsync(usuario, pagina, somenteNaoLidas, arquivadas, ct))
            : Unauthorized();

    [HttpGet("nao-lidas/total")]
    public async Task<IActionResult> Total(CancellationToken ct)
        => Identificar(out var usuario)
            ? Ok(new { total = await notificacoes.ContarNaoLidasAsync(usuario, ct) })
            : Unauthorized();

    [HttpPut("{id:guid}/lida")]
    public async Task<IActionResult> MarcarLida(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        return await notificacoes.MarcarLidaAsync(usuario, id, ct) ? NoContent() : NotFound();
    }

    [HttpPut("{id:guid}/arquivo")]
    public Task<IActionResult> Arquivar(Guid id, CancellationToken ct) => AlterarArquivo(id, true, ct);

    [HttpDelete("{id:guid}/arquivo")]
    public Task<IActionResult> Desarquivar(Guid id, CancellationToken ct) => AlterarArquivo(id, false, ct);

    private async Task<IActionResult> AlterarArquivo(Guid id, bool arquivar, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        return await notificacoes.ArquivarAsync(usuario, id, arquivar, ct) ? NoContent() : NotFound();
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
