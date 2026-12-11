using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParallelMe.Application.Abstractions.Privacidade;
using static ParallelMe.Application.Abstractions.Privacidade.StatusEncerramentoConta;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/privacidade/encerramentos")]
public sealed class EncerramentoContaController(IEncerramentoConta encerramento) : ControllerBase
{
    [HttpGet("prontidao")]
    public Task<IActionResult> Avaliar(CancellationToken ct)
        => Consultar(u => encerramento.AvaliarAsync(u, ct));

    [HttpPost]
    public async Task<IActionResult> Solicitar(CancellationToken ct)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var pedido = await encerramento.SolicitarAsync(usuario, ct);
        return pedido is null ? Forbid() : CreatedAtAction(nameof(Obter), new { id = pedido.EncerramentoId }, pedido);
    }

    [HttpGet]
    public Task<IActionResult> Listar([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => encerramento.ListarAsync(u, pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct)
        => Consultar(u => encerramento.ObterAsync(u, id, ct));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancelar(Guid id, CancellationToken ct)
        => Identificar(out var usuario) ? Responder(await encerramento.CancelarAsync(usuario, id, ct)) : Unauthorized();

    [HttpGet("vidas-pendentes")]
    public Task<IActionResult> Vidas([Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => encerramento.VidasPendentesAsync(u, pagina, ct));

    [HttpGet("pendencias-financeiras")]
    public Task<IActionResult> Financeiro(CancellationToken ct)
        => Consultar(u => encerramento.FinanceiroAsync(u, ct));

    [HttpGet("{id:guid}/historico")]
    public Task<IActionResult> Historico(Guid id, CancellationToken ct)
        => Consultar(u => encerramento.HistoricoAsync(u, id, ct));

    [HttpPost("{id:guid}/confirmacao")]
    [EnableRateLimiting("ReautenticacaoSensivel")]
    public async Task<IActionResult> Confirmar(Guid id, ConfirmarEncerramentoConta dados, CancellationToken ct)
    {
        if (!Identificar(out var usuario) || !Guid.TryParse(User.FindFirst("sid")?.Value, out var sessao) ||
            sessao == Guid.Empty)
            return Unauthorized();
        if (dados.ConfirmoEncerramento != true)
            return BadRequest(new { codigo = "ENCERRAMENTO_CONFIRMACAO_OBRIGATORIA" });

        var resultado = await encerramento.ConfirmarAsync(usuario, sessao, id, dados.SenhaAtual, ct);
        return Responder(resultado.Status, resultado.Pendencias);
    }

    [HttpGet("~/api/admin/privacidade/encerramentos")]
    public async Task<IActionResult> ListarAdministrativo([RegularExpression("PENDENTE|CANCELADO|CONCLUIDO")] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        var pedidos = await encerramento.ListarAdministrativoAsync(operador, status, pagina, ct);
        return pedidos is null ? Forbid() : Ok(pedidos);
    }

    private async Task<IActionResult> Consultar<T>(Func<Guid, Task<T>> consulta)
    {
        if (!Identificar(out var usuario))
            return Unauthorized();
        var resposta = await consulta(usuario);
        return resposta is null ? NotFound() : Ok(resposta);
    }

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;

    private IActionResult Responder(StatusEncerramentoConta status, ResumoEncerramentoConta? pendencias = null)
        => status switch
        {
            Sucesso => NoContent(),
            NaoEncontrado => NotFound(),
            Proibido => Forbid(),
            Conflito when pendencias is not null => Conflict(new { codigo = "ENCERRAMENTO_COM_PENDENCIAS", pendencias }),
            Conflito => Conflict(new { codigo = "ENCERRAMENTO_ESTADO_INVALIDO" }),
            _ => throw new InvalidOperationException("Resultado de encerramento desconhecido.")
        };
}
