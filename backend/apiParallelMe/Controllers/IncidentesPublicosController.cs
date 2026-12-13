using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Admin;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/sistema/incidentes")]
public sealed class IncidentesPublicosController(IncidentesPublicos incidentes) : ControllerBase
{
    private const string Impactos = "LEVE|PARCIAL|GRAVE";
    private const string EstadosPublicos = "INVESTIGANDO|IDENTIFICADO|MONITORANDO|RESOLVIDO";

    [HttpGet]
    public Task<IActionResult> Listar([RegularExpression("RASCUNHO|" + EstadosPublicos)] string? estado,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(() => incidentes.ListarAsync(estado, pagina, ct), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => ConsultarAsync(() => incidentes.ObterAsync(id, ct), ct);

    [HttpPost]
    public async Task<IActionResult> Criar(CriarIncidenteRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (dados.IncidenteId == Guid.Empty)
            return BadRequest(new { codigo = "INCIDENTE_ID_OBRIGATORIO" });

        var resultado = await incidentes.CriarAsync(operador, dados.IncidenteId, dados.Titulo.Trim(), dados.Impacto, ct);
        return resultado.Status == StatusAviso.Sucesso
            ? CreatedAtAction(nameof(Obter), new { id = dados.IncidenteId }, resultado.Dados)
            : Responder(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid id, EditarIncidenteRequest dados, CancellationToken ct)
        => Identificar(out var operador)
            ? Responder(await incidentes.EditarAsync(operador, id, dados.VersaoRegistro, dados.Titulo.Trim(), dados.Impacto, ct))
            : Unauthorized();

    [HttpPost("{id:guid}/atualizacoes")]
    public async Task<IActionResult> Atualizar(Guid id, AtualizarIncidenteRequest dados, CancellationToken ct)
        => Identificar(out var operador)
            ? Responder(await incidentes.AtualizarAsync(operador, id, dados.VersaoRegistro, dados.Estado, dados.Mensagem.Trim(), ct))
            : Unauthorized();

    [AllowAnonymous]
    [HttpGet("/api/status/incidentes")]
    public async Task<IActionResult> Publicados(bool incluirResolvidos = false, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
        => Ok(await incidentes.PublicadosAsync(incluirResolvidos, pagina, ct));

    [AllowAnonymous]
    [HttpGet("/api/status/incidentes/{id:guid}")]
    public async Task<IActionResult> Publicado(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        var incidente = await incidentes.DetalharPublicadoAsync(id, pagina, ct);
        return incidente is null ? NotFound() : Ok(incidente);
    }

    [AllowAnonymous]
    [HttpGet("/api/status/incidentes/resumo")]
    public async Task<IActionResult> Resumo(CancellationToken ct) => Ok(await incidentes.ResumoAsync(ct));

    private async Task<IActionResult> ConsultarAsync<T>(Func<Task<T>> consultar, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await incidentes.PodeConsultarAsync(operador, ct))
            return Forbid();
        var dados = await consultar();
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder((StatusAviso Status, IncidenteAdmin? Dados) resultado) => resultado.Status switch
    {
        StatusAviso.Sucesso => Ok(resultado.Dados),
        StatusAviso.Proibido => Forbid(),
        StatusAviso.Ausente => NotFound(),
        StatusAviso.Conflito => Conflict(new { codigo = "INCIDENTE_ESTADO_OU_VERSAO_INCOMPATIVEL" }),
        _ => throw new InvalidOperationException("Status de incidente desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CriarIncidenteRequest(Guid IncidenteId, [Required, StringLength(160)] string Titulo,
        [Required, RegularExpression(Impactos)] string Impacto);
    public sealed record EditarIncidenteRequest([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro,
        [Required, StringLength(160)] string Titulo, [Required, RegularExpression(Impactos)] string Impacto);
    public sealed record AtualizarIncidenteRequest([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro,
        [Required, RegularExpression(EstadosPublicos)] string Estado, [Required, StringLength(2000)] string Mensagem);
}
