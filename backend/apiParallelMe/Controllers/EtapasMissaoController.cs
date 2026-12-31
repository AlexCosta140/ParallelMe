using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/missoes/{missao:guid}/etapas")]
public sealed class EtapasMissaoController(EtapasMissao etapas) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid missao, bool? concluida, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await etapas.PodeConsultarAsync(usuario, missao, ct)
            ? Ok(await etapas.ListarAsync(usuario, missao, concluida, pagina, ct))
            : NotFound();
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Obter(Guid missao, Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await etapas.ObterAsync(usuario, missao, id, ct) is { } etapa ? Ok(etapa) : NotFound();
    }

    [HttpGet("/api/missoes/{missao:guid}/progresso")]
    public async Task<IActionResult> Progresso(Guid missao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return await etapas.ProgressoAsync(usuario, missao, ct) is { } progresso ? Ok(progresso) : NotFound();
    }

    [HttpPost]
    public async Task<IActionResult> Criar(Guid missao, CriarEtapa dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.EtapaId == Guid.Empty)
            return BadRequest(new { codigo = "ETAPA_ID_OBRIGATORIO" });

        var resultado = await etapas.CriarAsync(usuario, missao, dados.EtapaId, dados.Titulo.Trim(), dados.Ordem, dados.Prazo, ct);
        return resultado == ResultadoDecisao.Sucesso
            ? CreatedAtAction(nameof(Obter), new { missao, id = dados.EtapaId }, new { dados.EtapaId })
            : Responder(resultado);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Editar(Guid missao, Guid id, EditarEtapa dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await etapas.EditarAsync(usuario, missao, id, dados.VersaoRegistro, dados.Titulo.Trim(),
                dados.Ordem, dados.Prazo, ct))
            : Unauthorized();

    [HttpPut("{id:guid}/conclusao")]
    public async Task<IActionResult> Conclusao(Guid missao, Guid id, ConcluirEtapa dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await etapas.ConcluirAsync(usuario, missao, id, dados.VersaoRegistro, dados.Concluida, ct))
            : Unauthorized();

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Remover(Guid missao, Guid id, [FromQuery, Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "ETAPA_VERSAO_INVALIDA" });
        return Responder(await etapas.RemoverAsync(usuario, missao, id, bytes, ct));
    }

    [HttpGet("/api/missoes/resumo")]
    public async Task<IActionResult> Resumo(CancellationToken ct) =>
        Identificar(out var usuario) ? Ok(await etapas.ResumoAsync(usuario, ct)) : Unauthorized();

    [HttpPut("/api/missoes/{missao:guid}")]
    public async Task<IActionResult> EditarMissao(Guid missao, EditarDadosMissao dados, CancellationToken ct)
        => Identificar(out var usuario)
            ? Responder(await etapas.EditarMissaoAsync(usuario, missao, dados.VersaoRegistro, dados.Titulo.Trim(),
                dados.AcaoPlanejada.Trim(), dados.Prazo, ct))
            : Unauthorized();

    [HttpDelete("/api/missoes/{missao:guid}")]
    public async Task<IActionResult> ExcluirMissao(Guid missao, [FromQuery, Required] string versao, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "MISSAO_VERSAO_INVALIDA" });
        return Responder(await etapas.ExcluirMissaoAsync(usuario, missao, bytes, ct));
    }

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        ResultadoDecisao.TransicaoInvalida => Conflict(new { codigo = "MISSAO_FINALIZADA" }),
        ResultadoDecisao.Conflito => Conflict(new { codigo = "MISSAO_OU_ETAPA_CONFLITO" }),
        _ => throw new InvalidOperationException("Resultado de etapa desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record CriarEtapa(Guid EtapaId, [Required, StringLength(200)] string Titulo,
        [Range(0, 10000)] int Ordem, DateOnly? Prazo);
    public sealed record EditarEtapa([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro,
        [Required, StringLength(200)] string Titulo, [Range(0, 10000)] int Ordem, DateOnly? Prazo);
    public sealed record EditarDadosMissao([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro,
        [Required, StringLength(200)] string Titulo, [Required, StringLength(4000)] string AcaoPlanejada, DateOnly? Prazo);
    public sealed record ConcluirEtapa([Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro, bool Concluida);
}
