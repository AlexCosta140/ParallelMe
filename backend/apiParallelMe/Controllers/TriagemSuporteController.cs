using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Infrastructure.Repositories.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte")]
public sealed class TriagemSuporteController(TriagemSuporte triagem) : ControllerBase
{
    [HttpGet("fila")]
    public Task<IActionResult> Fila(
        [RegularExpression("ABERTO|EM_ATENDIMENTO|AGUARDANDO_USUARIO|RESOLVIDO|ENCERRADO")] string? status,
        [RegularExpression("SEM_ATENDENTE|MEUS")] string? atribuicao,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(async operador => Ok(await triagem.FilaAsync(operador, status, atribuicao, pagina, ct)), ct);

    [HttpGet("fila/resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => ConsultarAsync(async operador => Ok(await triagem.ResumoAsync(operador, ct)), ct);

    [HttpGet("chamados/{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => ConsultarAsync(async _ => Dados(await triagem.ObterAsync(id, ct)), ct);

    [HttpGet("fila/atendentes")]
    public Task<IActionResult> Atendentes([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(async operador => await triagem.PodeGerirAsync(operador, ct)
            ? Ok(await triagem.AtendentesAsync(pagina, ct)) : Forbid(), ct);

    [HttpGet("chamados/{id:guid}/atribuicoes")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(async _ => Dados(await triagem.HistoricoAsync(id, pagina, ct)), ct);

    [HttpPut("chamados/{id:guid}/responsavel")]
    public async Task<IActionResult> Atribuir(Guid id, AtribuicaoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (dados.ResponsavelId == Guid.Empty)
            return BadRequest(new { codigo = "SUPORTE_RESPONSAVEL_INVALIDO" });
        var (resultado, chamado) = await triagem.AtribuirAsync(operador, id, dados.ResponsavelId ?? operador,
            dados.VersaoAtribuicao!.Value, ct);
        return Responder(resultado, chamado);
    }

    [HttpPost("chamados/{id:guid}/liberacao")]
    public async Task<IActionResult> Liberar(Guid id, LiberacaoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        var (resultado, chamado) = await triagem.AtribuirAsync(operador, id, null, dados.VersaoAtribuicao!.Value, ct);
        return Responder(resultado, chamado);
    }

    [HttpGet("avaliacoes/resumo")]
    public Task<IActionResult> ResumoAvaliacoes([Range(1, 365)] int dias = 30, CancellationToken ct = default)
        => ConsultarAsync(async operador => await triagem.PodeGerirAsync(operador, ct)
            ? Ok(await triagem.ResumoAvaliacoesAsync(dias, ct)) : Forbid(), ct);

    [HttpGet("/api/suporte/chamados/{id:guid}/avaliacao")]
    public async Task<IActionResult> SituacaoAvaliacao(Guid id, CancellationToken ct)
        => Identificar(out var usuario) ? Dados(await triagem.SituacaoAsync(usuario, id, ct)) : Unauthorized();

    [HttpPut("/api/suporte/chamados/{id:guid}/avaliacao")]
    public async Task<IActionResult> Avaliar(Guid id, AvaliacaoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var (resultado, avaliacao) = await triagem.AvaliarAsync(usuario, id, dados.Estrelas, ct);
        return Responder(resultado, avaliacao);
    }

    private async Task<IActionResult> ConsultarAsync(Func<Guid, Task<IActionResult>> consultar, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        return await triagem.PodeAtenderAsync(operador, ct) ? await consultar(operador) : Forbid();
    }

    private IActionResult Dados(object? dados) => dados is null ? NotFound() : Ok(dados);

    private IActionResult Responder(ResultadoTriagem resultado, object? dados) => resultado switch
    {
        ResultadoTriagem.Sucesso => Ok(dados),
        ResultadoTriagem.Proibido => Forbid(),
        ResultadoTriagem.NaoEncontrado => NotFound(),
        ResultadoTriagem.Conflito => Conflict(new { codigo = "SUPORTE_ESTADO_INCOMPATIVEL" }),
        ResultadoTriagem.AtendenteIndisponivel => Conflict(new { codigo = "SUPORTE_ATENDENTE_INDISPONIVEL" }),
        _ => throw new InvalidOperationException("Resultado de triagem desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record AtribuicaoRequest([Required, Range(typeof(long), "0", "9223372036854775807")] long? VersaoAtribuicao,
        Guid? ResponsavelId);
    public sealed record LiberacaoRequest([Required, Range(typeof(long), "0", "9223372036854775807")] long? VersaoAtribuicao);
    public sealed record AvaliacaoRequest([Range(1, 5)] int Estrelas);
}
