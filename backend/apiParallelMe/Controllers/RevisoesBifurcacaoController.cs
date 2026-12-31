using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/bifurcacoes/{id:guid}")]
public sealed class RevisoesBifurcacaoController(DecisoesVida decisoes) : ControllerBase
{
    [HttpGet("historico")]
    public async Task<IActionResult> Historico(Guid vidaId, Guid id, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var historico = await decisoes.HistoricoBifurcacaoAsync(usuario, vidaId, id, pagina, ct);
        return historico is null ? NotFound() : Ok(historico);
    }

    [HttpGet("alternativas/{alternativa:guid}/historico")]
    public async Task<IActionResult> HistoricoAlternativa(Guid vidaId, Guid id, Guid alternativa,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var historico = await decisoes.HistoricoAlternativaAsync(usuario, vidaId, id, alternativa, pagina, ct);
        return historico is null ? NotFound() : Ok(historico);
    }

    [HttpPut]
    public async Task<IActionResult> Editar(Guid vidaId, Guid id, EditarBifurcacao dados, CancellationToken ct) =>
        Identificar(out var usuario) ? Responder(await decisoes.EditarBifurcacaoAsync(usuario, vidaId, id,
            dados.VersaoRegistro, dados.Titulo.Trim(), dados.Decisao.Trim(), ct)) : Unauthorized();

    [HttpPut("alternativas/{alternativa:guid}")]
    public async Task<IActionResult> EditarOpcao(Guid vidaId, Guid id, Guid alternativa, EditarAlternativa dados,
        CancellationToken ct) =>
        Identificar(out var usuario) ? Responder(await decisoes.EditarAlternativaAsync(usuario, vidaId, id,
            alternativa, dados.VersaoRegistro, dados.Titulo.Trim(), dados.Consequencia.Trim(), dados.Classificacao, ct)) : Unauthorized();

    [HttpDelete]
    public Task<IActionResult> Excluir(Guid vidaId, Guid id, [FromQuery, Required] string versao, CancellationToken ct) =>
        ExcluirAsync(versao, (usuario, bytes) => decisoes.ExcluirBifurcacaoAsync(usuario, vidaId, id, bytes, ct));

    [HttpDelete("alternativas/{alternativa:guid}")]
    public Task<IActionResult> ExcluirOpcao(Guid vidaId, Guid id, Guid alternativa, [FromQuery, Required] string versao,
        CancellationToken ct) =>
        ExcluirAsync(versao, (usuario, bytes) => decisoes.ExcluirAlternativaAsync(usuario, vidaId, id, alternativa, bytes, ct));

    private async Task<IActionResult> ExcluirAsync(string versao, Func<Guid, byte[], Task<ResultadoDecisao>> excluir)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var bytes = new byte[8];
        if (!Convert.TryFromBase64String(versao, bytes, out var tamanho) || tamanho != bytes.Length)
            return BadRequest(new { codigo = "SIMULACAO_VERSAO_INVALIDA" });
        return Responder(await excluir(usuario, bytes));
    }

    private IActionResult Responder(ResultadoDecisao resultado) => resultado switch
    {
        ResultadoDecisao.Sucesso => NoContent(),
        ResultadoDecisao.NaoEncontrado => NotFound(),
        ResultadoDecisao.Proibido => Forbid(),
        ResultadoDecisao.Conflito => Conflict(new { codigo = "SIMULACAO_VERSAO_DESATUALIZADA" }),
        ResultadoDecisao.TransicaoInvalida => Conflict(new { codigo = "SIMULACAO_VINCULADA_A_MISSAO" }),
        _ => throw new InvalidOperationException("Resultado de revisão desconhecido.")
    };

    private bool Identificar(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record EditarBifurcacao([Required, StringLength(200)] string Titulo,
        [Required, StringLength(4000)] string Decisao, [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
    public sealed record EditarAlternativa([Required, StringLength(200)] string Titulo,
        [Required, StringLength(4000)] string Consequencia, [Range(3, 5)] byte Classificacao,
        [Required, MinLength(8), MaxLength(8)] byte[] VersaoRegistro);
}
