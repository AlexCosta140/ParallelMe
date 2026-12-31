using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte")]
public sealed class OrganizacaoAtendimentoController(OrganizacaoAtendimento organizacao) : ControllerBase
{
    [HttpGet("etiquetas")]
    public Task<IActionResult> Etiquetas(bool incluirInativas, [StringLength(80)] string? termo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        ConsultarAsync(incluirInativas, () => organizacao.ListarEtiquetasAsync(incluirInativas, termo?.Trim(), pagina, ct), ct);

    [HttpGet("etiquetas/{id:guid}")]
    public Task<IActionResult> Etiqueta(Guid id, bool incluirInativas, CancellationToken ct) =>
        ConsultarAsync(incluirInativas, () => organizacao.ObterEtiquetaAsync(id, incluirInativas, ct), ct);

    [HttpPost("etiquetas")]
    public async Task<IActionResult> CriarEtiqueta(NovaEtiqueta dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var id = Guid.NewGuid();
        var resultado = await organizacao.SalvarEtiquetaAsync(operador, id, dados.Nome.Trim(), dados.Descricao?.Trim(),
            true, null, ct);
        return resultado == ResultadoOrganizacao.Sucesso
            ? CreatedAtAction(nameof(Etiqueta), new { id }, new { etiquetaId = id })
            : Responder(resultado);
    }

    [HttpPut("etiquetas/{id:guid}")]
    public async Task<IActionResult> EditarEtiqueta(Guid id, EditarEtiquetaDados dados, CancellationToken ct) =>
        Identificar(out var operador)
            ? Responder(await organizacao.SalvarEtiquetaAsync(operador, id, dados.Nome.Trim(), dados.Descricao?.Trim(),
                dados.Ativa, dados.VersaoRegistro, ct))
            : Unauthorized();

    [HttpGet("chamados/{id:guid}/etiquetas")]
    public Task<IActionResult> EtiquetasChamado(Guid id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) =>
        ConsultarAsync(false, async () => await organizacao.ExisteChamadoAsync(id, ct)
            ? await organizacao.EtiquetasChamadoAsync(id, pagina, ct) : null, ct);

    [HttpGet("etiquetas/{id:guid}/chamados")]
    public Task<IActionResult> ChamadosEtiqueta(Guid id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) =>
        ConsultarAsync(false, async () => await organizacao.ObterEtiquetaAsync(id, true, ct) is not null
            ? await organizacao.ChamadosEtiquetaAsync(id, pagina, ct) : null, ct);

    [HttpPut("chamados/{id:guid}/etiquetas/{etiqueta:guid}")]
    public Task<IActionResult> Vincular(Guid id, Guid etiqueta, CancellationToken ct) =>
        AlterarVinculoAsync(id, etiqueta, true, ct);

    [HttpDelete("chamados/{id:guid}/etiquetas/{etiqueta:guid}")]
    public Task<IActionResult> Remover(Guid id, Guid etiqueta, CancellationToken ct) =>
        AlterarVinculoAsync(id, etiqueta, false, ct);

    [HttpGet("modelos-resposta")]
    public Task<IActionResult> Modelos(bool incluirInativos, [StringLength(100)] string? termo,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        ConsultarAsync(incluirInativos, () => organizacao.ListarModelosAsync(incluirInativos, termo?.Trim(), pagina, ct), ct);

    [HttpGet("modelos-resposta/{id:guid}")]
    public Task<IActionResult> Modelo(Guid id, bool incluirInativos, CancellationToken ct) =>
        ConsultarAsync(incluirInativos, () => organizacao.ObterModeloAsync(id, incluirInativos, ct), ct);

    [HttpPost("modelos-resposta")]
    public async Task<IActionResult> CriarModelo(NovoModelo dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var id = Guid.NewGuid();
        var resultado = await organizacao.SalvarModeloAsync(operador, id, dados.Titulo.Trim(), dados.Texto.Trim(),
            true, null, ct);
        return resultado == ResultadoOrganizacao.Sucesso
            ? CreatedAtAction(nameof(Modelo), new { id }, new { modeloId = id })
            : Responder(resultado);
    }

    [HttpPut("modelos-resposta/{id:guid}")]
    public async Task<IActionResult> EditarModelo(Guid id, EditarModeloDados dados, CancellationToken ct) =>
        Identificar(out var operador)
            ? Responder(await organizacao.SalvarModeloAsync(operador, id, dados.Titulo.Trim(), dados.Texto.Trim(),
                dados.Ativo, dados.VersaoRegistro, ct))
            : Unauthorized();

    private async Task<IActionResult> AlterarVinculoAsync(Guid chamado, Guid etiqueta, bool vincular, CancellationToken ct) =>
        Identificar(out var operador) ? Responder(await organizacao.VincularAsync(operador, chamado, etiqueta, vincular, ct))
            : Unauthorized();

    private async Task<IActionResult> ConsultarAsync<T>(bool incluirInativos, Func<Task<T>> consultar, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await organizacao.PodeConsultarAsync(operador, incluirInativos, ct))
            return Forbid();
        var dados = await consultar();
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoOrganizacao resultado) => resultado switch
    {
        ResultadoOrganizacao.Sucesso => NoContent(),
        ResultadoOrganizacao.Proibido => Forbid(),
        ResultadoOrganizacao.Ausente => NotFound(),
        ResultadoOrganizacao.Conflito => Conflict(new { codigo = "ORGANIZACAO_SUPORTE_CONFLITO" }),
        _ => throw new InvalidOperationException("Resultado de organização desconhecido.")
    };

    private bool Identificar(out Guid operador) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;

    public sealed record NovaEtiqueta([Required, StringLength(80)] string Nome, [StringLength(300)] string? Descricao);
    public sealed record EditarEtiquetaDados([Required, StringLength(80)] string Nome, [StringLength(300)] string? Descricao,
        [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro, bool Ativa);
    public sealed record NovoModelo([Required, StringLength(100)] string Titulo, [Required, StringLength(4000)] string Texto);
    public sealed record EditarModeloDados([Required, StringLength(100)] string Titulo, [Required, StringLength(4000)] string Texto,
        [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro, bool Ativo);
}
