using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Notificacoes;
using static ParallelMe.Application.Abstractions.Notificacoes.StatusMonitorEmail;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/notificacoes/email")]
public sealed class MonitorEmailTransacionalController(IMonitorEmailTransacional monitor) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Listar([RegularExpression("PENDENTE|PROCESSANDO|ENVIADO|FALHOU|CANCELADO")] string? status,
        [StringLength(60)] string? tipo, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => monitor.ListarAsync(u, status, tipo?.Trim(), pagina, ct));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Obter(Guid id, CancellationToken ct) => Consultar(u => monitor.ObterAsync(u, id, ct));

    [HttpGet("{id:guid}/tentativas")]
    public Task<IActionResult> Tentativas(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
        => Consultar(u => monitor.TentativasAsync(u, id, pagina, ct));

    [HttpGet("resumo")]
    public Task<IActionResult> Resumo([Range(1, 720)] int horas = 24, CancellationToken ct = default)
        => Consultar(u => monitor.ResumoAsync(u, horas, ct));

    private async Task<IActionResult> Consultar<T>(Func<Guid, Task<ResultadoMonitorEmail<T>>> consultar)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var operador) || operador == Guid.Empty)
            return Unauthorized();

        var resultado = await consultar(operador);
        return resultado.Status switch
        {
            Sucesso => Ok(resultado.Dados),
            Proibido => Forbid(),
            NaoEncontrado => NotFound(),
            _ => throw new InvalidOperationException("Resultado de monitoramento desconhecido.")
        };
    }
}
