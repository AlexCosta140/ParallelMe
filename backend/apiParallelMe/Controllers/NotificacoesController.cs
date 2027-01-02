using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Notificacoes;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/notificacoes")]
public sealed class NotificacoesController(INotificacoesUsuario notificacoes, IAlertasCotaEmail alertas) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1,
        bool somenteNaoLidas = false, bool arquivadas = false, bool prioritarias = false, CancellationToken ct = default,
        [StringLength(80)] string? categoria = null, bool agruparPorCategoria = false)
        => Identificar(out var usuario)
            ? Ok(await notificacoes.ListarAsync(usuario, pagina, somenteNaoLidas, arquivadas, ct, prioritarias,
                categoria?.Trim(), agruparPorCategoria))
            : Unauthorized();

    [HttpGet("categorias")]
    public async Task<IActionResult> Categorias(bool somenteNaoLidas = false, bool arquivadas = false,
        bool prioritarias = false, CancellationToken ct = default)
        => Identificar(out var usuario)
            ? Ok(await notificacoes.CategoriasAsync(usuario, somenteNaoLidas, arquivadas, prioritarias, ct))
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

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        var notificacao = await notificacoes.ObterAsync(usuario, id, ct);
        return notificacao is null ? NotFound() : Ok(notificacao);
    }

    [HttpDelete("{id:guid}/lida")]
    public async Task<IActionResult> MarcarNaoLida(Guid id, CancellationToken ct)
        => Identificar(out var usuario)
            ? await notificacoes.MarcarNaoLidaAsync(usuario, id, ct) ? NoContent() : NotFound()
            : Unauthorized();

    [HttpPut("lidas")]
    public async Task<IActionResult> MarcarTodasLidas(DateTimeOffset? ate, CancellationToken ct,
        [StringLength(80)] string? categoria = null, bool prioritarias = false)
        => Identificar(out var usuario)
            ? Ok(new { atualizadas = await notificacoes.MarcarTodasLidasAsync(usuario, ate?.UtcDateTime, ct,
                string.IsNullOrWhiteSpace(categoria) ? null : categoria.Trim(), prioritarias) })
            : Unauthorized();

    [HttpGet("preferencias/alertas-cota/email")]
    public async Task<IActionResult> PreferenciaEmail(CancellationToken ct)
        => Identificar(out var usuario) ? Ok(await alertas.ConsultarAsync(usuario, ct)) : Unauthorized();

    [HttpPut("preferencias/alertas-cota/email")]
    public Task<IActionResult> InscreverEmail(CancellationToken ct) => AlterarEmail(true, ct);

    [HttpDelete("preferencias/alertas-cota/email")]
    public Task<IActionResult> CancelarEmail(CancellationToken ct) => AlterarEmail(false, ct);

    private async Task<IActionResult> AlterarEmail(bool inscrever, CancellationToken ct)
        => Identificar(out var usuario) ? Ok(await alertas.AlterarAsync(usuario, inscrever, ct)) : Unauthorized();

    private async Task<IActionResult> AlterarArquivo(Guid id, bool arquivar, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();

        return await notificacoes.ArquivarAsync(usuario, id, arquivar, ct) ? NoContent() : NotFound();
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
