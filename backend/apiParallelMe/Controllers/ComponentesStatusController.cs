using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema")]
public sealed class ComponentesStatusController(ComponentesStatus componentes) : ControllerBase
{
    private const string FormatoSlug = "^[a-z0-9]+(?:-[a-z0-9]+)*$";

    [HttpGet("componentes-status")]
    public Task<IActionResult> Listar(bool incluirInativos, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        ConsultarAsync(() => componentes.ListarAsync(incluirInativos, pagina, ct), ct);

    [HttpGet("componentes-status/{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) =>
        ConsultarAsync(() => componentes.ObterAsync(id, ct), ct);

    [HttpPost("componentes-status")]
    public async Task<IActionResult> Criar(CriarComponente dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var id = Guid.NewGuid();
        var resultado = await componentes.SalvarAsync(operador, id, dados.Slug, dados.Nome.Trim(), dados.Descricao?.Trim(),
            dados.Ordem, true, null, ct);
        return resultado == StatusAviso.Sucesso
            ? CreatedAtAction(nameof(Obter), new { id }, new { componenteId = id })
            : Responder(resultado);
    }

    [HttpPut("componentes-status/{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarComponente dados, CancellationToken ct) =>
        Identificar(out var operador)
            ? Responder(await componentes.SalvarAsync(operador, id, "", dados.Nome.Trim(), dados.Descricao?.Trim(),
                dados.Ordem, dados.Ativo, dados.VersaoRegistro, ct))
            : Unauthorized();

    [HttpGet("incidentes/{id:guid}/componentes")]
    public Task<IActionResult> DoIncidente(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        ConsultarAsync(() => componentes.DoIncidenteAsync(id, pagina, ct), ct);

    [HttpPut("incidentes/{id:guid}/componentes/{componente:guid}")]
    public Task<IActionResult> Vincular(Guid id, Guid componente, CancellationToken ct) =>
        AlterarVinculoAsync(id, componente, true, ct);

    [HttpDelete("incidentes/{id:guid}/componentes/{componente:guid}")]
    public Task<IActionResult> Remover(Guid id, Guid componente, CancellationToken ct) =>
        AlterarVinculoAsync(id, componente, false, ct);

    [AllowAnonymous]
    [HttpGet("/api/status/componentes")]
    public async Task<IActionResult> Publicos([Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        Ok(await componentes.PublicosAsync(pagina, ct));

    [AllowAnonymous]
    [HttpGet("/api/status/componentes/{slug}")]
    public async Task<IActionResult> Publico([RegularExpression(FormatoSlug), StringLength(80)] string slug, CancellationToken ct) =>
        await componentes.PublicoAsync(slug, ct) is { } componente ? Ok(componente) : NotFound();

    [AllowAnonymous]
    [HttpGet("/api/status/componentes/{slug}/incidentes")]
    public async Task<IActionResult> Incidentes([RegularExpression(FormatoSlug), StringLength(80)] string slug, bool incluirResolvidos,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        await componentes.IncidentesAsync(slug, incluirResolvidos, pagina, ct) is { } incidentes ? Ok(incidentes) : NotFound();

    private async Task<IActionResult> AlterarVinculoAsync(Guid incidente, Guid componente, bool vincular, CancellationToken ct) =>
        Identificar(out var operador)
            ? Responder(await componentes.VincularAsync(operador, incidente, componente, vincular, ct))
            : Unauthorized();

    private async Task<IActionResult> ConsultarAsync<T>(Func<Task<T>> consultar, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await componentes.PodeConsultarAsync(operador, ct))
            return Forbid();
        var dados = await consultar();
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(StatusAviso resultado) => resultado switch
    {
        StatusAviso.Sucesso => NoContent(),
        StatusAviso.Proibido => Forbid(),
        StatusAviso.Ausente => NotFound(),
        StatusAviso.Conflito => Conflict(new { codigo = "COMPONENTE_STATUS_CONFLITO" }),
        _ => throw new InvalidOperationException("Resultado de componente desconhecido.")
    };

    private bool Identificar(out Guid operador) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;

    public sealed record CriarComponente([Required, RegularExpression(FormatoSlug), StringLength(80)] string Slug,
        [Required, StringLength(120)] string Nome, [StringLength(300)] string? Descricao, [Range(0, 10000)] int Ordem);
    public sealed record EditarComponente([Required, StringLength(120)] string Nome, [StringLength(300)] string? Descricao,
        [Range(0, 10000)] int Ordem, bool Ativo, [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
}
