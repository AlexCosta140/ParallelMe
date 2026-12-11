using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/financeiro/conciliacoes-adicionais")]
public sealed class ConciliacaoAdicionaisController(ConciliacaoAdicionais conciliacao, FluxoPagamentos pagamentos) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Fila(string? estado, bool? atribuidas, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(async () =>
        {
            estado = estado?.Trim().ToUpperInvariant();
            if (estado is not (null or "PENDENTE" or "EM_ANALISE" or "EM_ESTORNO" or "ESTORNO_FALHOU" or "RESOLVIDA"))
                return BadRequest(new { codigo = "CONCILIACAO_ESTADO_INVALIDO" });
            return Ok(await conciliacao.FilaAsync(estado, atribuidas, pagina, ct));
        }, ct);

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo(CancellationToken ct)
        => ConsultarAsync(async () => Ok(await conciliacao.ResumoAsync(ct)), ct);

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Detalhe(Guid id, CancellationToken ct)
        => ConsultarAsync(async () => Dados(await conciliacao.ObterAsync(id, ct)), ct);

    [HttpGet("{id:guid}/historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(async () => Dados(await conciliacao.HistoricoAsync(id, pagina, ct)), ct);

    [HttpGet("{id:guid}/estornos")]
    public Task<IActionResult> Estornos(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => ConsultarAsync(async () => Dados(await conciliacao.EstornosAsync(id, pagina, ct)), ct);

    [HttpPut("{id:guid}/responsavel")]
    public Task<IActionResult> Assumir(Guid id, VersaoRequest dados, CancellationToken ct)
        => AtribuirAsync(id, dados, true, ct);

    [HttpPost("{id:guid}/liberacao")]
    public Task<IActionResult> Liberar(Guid id, VersaoRequest dados, CancellationToken ct)
        => AtribuirAsync(id, dados, false, ct);

    [HttpPost("{id:guid}/anotacoes")]
    public async Task<IActionResult> Anotar(Guid id, AnotacaoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CONCILIACAO_CHAVE_INVALIDA" });
        var resultado = await conciliacao.AnotarAsync(usuario, id, dados.Idempotencia, dados.Anotacao.Trim(), ct);
        return resultado == ResultadoFinanceiro.Sucesso ? NoContent() : Responder(resultado);
    }

    [HttpPost("{id:guid}/estorno")]
    public async Task<IActionResult> Estornar(Guid id, EstornoIntegralRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.Idempotencia == Guid.Empty)
            return BadRequest(new { codigo = "CONCILIACAO_CHAVE_INVALIDA" });
        var (resultado, estorno) = await pagamentos.EstornarAdicionalEmConciliacaoAsync(usuario, id, dados.Idempotencia, dados.Motivo, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(estorno) : Responder(resultado);
    }

    [HttpGet("/api/comercial/adicionais/{id:guid}/conciliacao")]
    public async Task<IActionResult> DoTitular(Guid id, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        return Dados(await conciliacao.DoTitularAsync(usuario, id, ct));
    }

    private async Task<IActionResult> AtribuirAsync(Guid id, VersaoRequest dados, bool assumir, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (dados.VersaoRegistro.Length != 8)
            return BadRequest(new { codigo = "CONCILIACAO_VERSAO_INVALIDA" });
        var (resultado, caso) = await conciliacao.AtribuirAsync(usuario, id, assumir, dados.VersaoRegistro, ct);
        return resultado == ResultadoFinanceiro.Sucesso ? Ok(caso) : Responder(resultado);
    }

    private async Task<IActionResult> ConsultarAsync(Func<Task<IActionResult>> consultar, CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        if (!await conciliacao.PodeConsultarAsync(usuario, ct))
            return Forbid();
        return await consultar();
    }

    private IActionResult Dados(object? dados) => dados is null ? NotFound() : Ok(dados);

    private IActionResult Responder(ResultadoFinanceiro resultado) => resultado switch
    {
        ResultadoFinanceiro.NaoEncontrado => NotFound(),
        ResultadoFinanceiro.Proibido => Forbid(),
        ResultadoFinanceiro.Conflito => Conflict(new { codigo = "CONCILIACAO_ESTADO_INCOMPATIVEL" }),
        _ => throw new InvalidOperationException("Resultado financeiro desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    public sealed record VersaoRequest([Required] byte[] VersaoRegistro);
    public sealed record AnotacaoRequest(Guid Idempotencia, [Required, StringLength(500)] string Anotacao);
    public sealed record EstornoIntegralRequest(Guid Idempotencia, [Required, StringLength(500)] string Motivo);
}
