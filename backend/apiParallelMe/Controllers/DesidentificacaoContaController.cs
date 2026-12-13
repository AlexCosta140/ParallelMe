using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Privacidade;
using static ParallelMe.Application.Abstractions.Privacidade.StatusDesidentificacao;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/privacidade/desidentificacoes")]
public sealed class DesidentificacaoContaController(IDesidentificacaoConta desidentificacao) : ControllerBase
{
    [HttpGet("contas")]
    public Task<IActionResult> Contas([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => desidentificacao.ContasAsync(u, pagina, ct));

    [HttpGet("contas/{usuarioId:guid}/prontidao")]
    public Task<IActionResult> Prontidao(Guid usuarioId, CancellationToken ct)
        => Executar(u => desidentificacao.ProntidaoAsync(u, usuarioId, ct));

    [HttpPost("contas/{usuarioId:guid}/pedidos")]
    public Task<IActionResult> Solicitar(Guid usuarioId, MotivoDesidentificacao dados, CancellationToken ct)
        => Executar(u => desidentificacao.CriarAsync(u, usuarioId, dados.Motivo, ct),
            pedido => CreatedAtAction(nameof(Obter), new { id = pedido.PedidoId }, pedido));

    [HttpGet]
    public Task<IActionResult> Listar([RegularExpression("PENDENTE|APROVADO|REJEITADO|CANCELADO|APLICADO")] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => desidentificacao.PedidosAsync(u, status, pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => Executar(u => desidentificacao.ObterAsync(u, id, ct));

    [HttpGet("{id:guid}/historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Executar(u => desidentificacao.HistoricoAsync(u, id, pagina, ct));

    [HttpPost("{id:guid}/aprovacao")]
    public Task<IActionResult> Aprovar(Guid id, AprovarDesidentificacao dados, CancellationToken ct)
        => dados.RetencaoRevisada == true
            ? Executar(u => desidentificacao.DecidirAsync(u, id, DecisaoDesidentificacao.Aprovar, dados.Motivo, ct))
            : Task.FromResult<IActionResult>(BadRequest(new { codigo = "REVISAO_RETENCAO_OBRIGATORIA" }));

    [HttpPost("{id:guid}/rejeicao")]
    public Task<IActionResult> Rejeitar(Guid id, MotivoDesidentificacao dados, CancellationToken ct)
        => Executar(u => desidentificacao.DecidirAsync(u, id, DecisaoDesidentificacao.Rejeitar, dados.Motivo, ct));

    [HttpPost("{id:guid}/cancelamento")]
    public Task<IActionResult> Cancelar(Guid id, MotivoDesidentificacao dados, CancellationToken ct)
        => Executar(u => desidentificacao.DecidirAsync(u, id, DecisaoDesidentificacao.Cancelar, dados.Motivo, ct));

    [HttpPost("{id:guid}/aplicacao")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public Task<IActionResult> Aplicar(Guid id, AplicarDesidentificacao dados, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sid")?.Value, out var sessao) || sessao == Guid.Empty)
            return Task.FromResult<IActionResult>(Unauthorized());
        if (dados.ConfirmoRemocao != true)
            return Task.FromResult<IActionResult>(BadRequest(new { codigo = "CONFIRMACAO_REMOCAO_OBRIGATORIA" }));

        return Executar(u => desidentificacao.AplicarAsync(u, sessao, id, dados.SenhaAtual, dados.Motivo, ct));
    }

    private async Task<IActionResult> Executar<T>(Func<Guid, Task<ResultadoDesidentificacao<T>>> acao,
        Func<T, IActionResult>? sucesso = null)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var resultado = await acao(operador);
        return resultado.Status switch
        {
            Sucesso => sucesso is null ? Ok(resultado.Dados) : sucesso(resultado.Dados!),
            Proibido => Forbid(),
            NaoEncontrado => NotFound(),
            Invalido => BadRequest(new { codigo = "DESIDENTIFICACAO_DADOS_INVALIDOS" }),
            Conflito => Conflict(new { codigo = "DESIDENTIFICACAO_ESTADO_OU_PENDENCIAS" }),
            _ => throw new InvalidOperationException("Resultado de desidentificação desconhecido.")
        };
    }
}
