using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Suporte;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/admin/suporte/chamados")]
public sealed class AtendimentoSuporteController(IAtendimentoSuporte atendimento) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar([StringLength(30)] string? status,
        [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        var chamados = await atendimento.ListarAsync(operador, status, pagina, ct);
        return chamados is null ? Forbid() : Ok(chamados);
    }

    [HttpGet("{id:guid}/mensagens")]
    public async Task<IActionResult> Mensagens(Guid id, [Range(1, 10000)] int pagina = 1, CancellationToken ct = default)
    {
        if (!Identificar(out var operador))
            return Unauthorized();

        var (resultado, mensagens) = await atendimento.MensagensAsync(operador, id, pagina, ct);
        return resultado == ResultadoAtendimento.Sucesso ? Ok(mensagens) : Responder(resultado);
    }

    [HttpPost("{id:guid}/atendimento")]
    public async Task<IActionResult> Atender(Guid id, AtenderChamadoRequest dados, CancellationToken ct)
    {
        if (!Identificar(out var operador))
            return Unauthorized();
        if (string.IsNullOrWhiteSpace(dados.Mensagem) && dados.NovoStatus is null)
            return BadRequest(new { codigo = "SUPORTE_ATENDIMENTO_VAZIO" });

        return Responder(await atendimento.AtenderAsync(operador, id, dados, ct));
    }

    private IActionResult Responder(ResultadoAtendimento resultado) => resultado switch
    {
        ResultadoAtendimento.Sucesso => NoContent(),
        ResultadoAtendimento.NaoEncontrado => NotFound(),
        ResultadoAtendimento.Proibido => Forbid(),
        ResultadoAtendimento.TransicaoInvalida => Conflict(new { codigo = "SUPORTE_TRANSICAO_INVALIDA" }),
        _ => throw new InvalidOperationException("Resultado de atendimento desconhecido.")
    };

    private bool Identificar(out Guid usuario)
        => Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
