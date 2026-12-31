using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/missoes/{missao:guid}/lembretes")]
public sealed class LembretesMissoesController(LembretesMissoes lembretes) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid missao, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await lembretes.ExisteMissaoAsync(usuario, missao, ct)
            ? Ok(await lembretes.ListarAsync(usuario, missao, pagina, ct)) : NotFound();
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid missao, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var item = await lembretes.ObterAsync(usuario, missao, id, ct);
        return item is null ? NotFound() : Ok(item);
    }

    [HttpGet("/api/missoes/lembretes/proximos")]
    public async Task<IActionResult> Proximos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        Identificar(out var usuario) ? Ok(await lembretes.ProximosAsync(usuario, pagina, ct)) : Unauthorized();

    [HttpPost]
    public async Task<IActionResult> Criar(Guid missao, NovoLembrete dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var id = Guid.NewGuid();
        var resultado = await lembretes.CriarAsync(usuario, missao, id, dados.AgendadoEm!.Value, ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(Obter), new { missao, id }, new { lembreteId = id })
            : Responder(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Reagendar(Guid missao, Guid id, ReagendarLembrete dados, CancellationToken ct) =>
        Identificar(out var usuario)
            ? Responder(await lembretes.AlterarAsync(usuario, missao, id, dados.Versao, dados.AgendadoEm, ct))
            : Unauthorized();

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancelar(Guid missao, Guid id, [FromQuery, Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "LEMBRETE_VERSAO_INVALIDA" });
        return Responder(await lembretes.AlterarAsync(usuario, missao, id, bytes, null, ct));
    }

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        _ => Conflict(new { codigo = "LEMBRETE_DATA_ESTADO_OU_VERSAO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record NovoLembrete([Required] DateTimeOffset? AgendadoEm);
    public sealed record ReagendarLembrete([Required] DateTimeOffset? AgendadoEm, [Required, MinLength(8), MaxLength(8)] byte[] Versao);
}
