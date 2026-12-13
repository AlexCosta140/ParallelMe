using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Infrastructure.Repositories.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte")]
public sealed class PrioridadesAtendimentoController(PrioridadesAtendimento atendimento) : ControllerBase
{
    private const string Prioridades = "BAIXA|NORMAL|ALTA|CRITICA";

    [HttpGet("fila/prioridades")]
    public Task<IActionResult> Fila([RegularExpression(Prioridades)] string? prioridade, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default) => ConsultarAsync(_ => atendimento.FilaAsync(prioridade, pagina, ct), ct);

    [HttpGet("chamados/{id:guid}/prioridade")]
    public Task<IActionResult> Prioridade(Guid id, CancellationToken ct) =>
        ConsultarAsync(_ => atendimento.PrioridadeAsync(id, ct), ct);

    [HttpGet("chamados/{id:guid}/prioridade/historico")]
    public Task<IActionResult> Historico(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        ConsultarAsync(_ => atendimento.HistoricoAsync(id, pagina, ct), ct);

    [HttpPut("chamados/{id:guid}/prioridade")]
    public async Task<IActionResult> Alterar(Guid id, AlterarPrioridade dados, CancellationToken ct) =>
        Identificar(out var operador)
            ? Responder(await atendimento.AlterarPrioridadeAsync(operador, id, dados.Prioridade, dados.Versao, dados.Motivo.Trim(), ct))
            : Unauthorized();

    [HttpGet("chamados/acompanhados")]
    public Task<IActionResult> Acompanhados([Range(1, 10000)] int pagina = 1, CancellationToken ct = default) =>
        ConsultarAsync(u => atendimento.AcompanhadosAsync(u, pagina, ct), ct);

    [HttpGet("chamados/{id:guid}/acompanhamento")]
    public Task<IActionResult> Acompanhamento(Guid id, CancellationToken ct) =>
        ConsultarAsync(u => atendimento.AcompanhamentoAsync(u, id, ct), ct);

    [HttpPut("chamados/{id:guid}/acompanhamento")]
    public Task<IActionResult> Seguir(Guid id, CancellationToken ct) => AlterarAcompanhamentoAsync(id, true, ct);

    [HttpDelete("chamados/{id:guid}/acompanhamento")]
    public Task<IActionResult> DeixarDeSeguir(Guid id, CancellationToken ct) => AlterarAcompanhamentoAsync(id, false, ct);

    private async Task<IActionResult> AlterarAcompanhamentoAsync(Guid id, bool seguir, CancellationToken ct) =>
        Identificar(out var operador) ? Responder(await atendimento.SeguirAsync(operador, id, seguir, ct)) : Unauthorized();

    private async Task<IActionResult> ConsultarAsync<T>(Func<Guid, Task<T>> ler, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (!await atendimento.PermitidoAsync(operador, ct))
            return Forbid();
        var dados = await ler(operador);
        return dados is null ? NotFound() : Ok(dados);
    }

    private IActionResult Responder(ResultadoAtendimento resultado) => resultado switch
    {
        ResultadoAtendimento.Sucesso => NoContent(),
        ResultadoAtendimento.Proibido => Forbid(),
        ResultadoAtendimento.NaoEncontrado => NotFound(),
        _ => Conflict(new { codigo = "CHAMADO_ESTADO_OU_VERSAO_INCOMPATIVEL" })
    };

    private bool Identificar(out Guid operador) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out operador) && operador != Guid.Empty;

    public sealed record AlterarPrioridade([Required, RegularExpression(Prioridades)] string Prioridade,
        [Range(0, long.MaxValue)] long Versao, [Required, StringLength(500)] string Motivo);
}
