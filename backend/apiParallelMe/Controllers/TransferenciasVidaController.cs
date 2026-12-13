using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;

namespace apiParallelMe.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/vidas/{vidaId:guid}/transferencias")]
public sealed class TransferenciasVidaController(ITransferenciaVidaRepository transferencias) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(Guid vidaId, [Range(1, 10000)] int pagina = 1,
        CancellationToken ct = default)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        var itens = await transferencias.ListarAsync(usuario, vidaId, pagina, ct);
        return itens is null ? NotFound() : Ok(itens);
    }

    [HttpPost]
    public async Task<IActionResult> Solicitar(Guid vidaId, SolicitarTransferenciaRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();
        if (dados.DestinatarioId == Guid.Empty || dados.DestinatarioId == usuario)
            return BadRequest(new { codigo = "TRANSFERENCIA_DESTINATARIO_INVALIDO" });

        var (resultado, id) = await transferencias.SolicitarAsync(usuario, vidaId, dados, ct);
        return resultado == ResultadoTransferencia.Sucesso ? Accepted(new { transferenciaId = id }) : ResponderResultado(resultado);
    }

    [HttpPost("{id:guid}/responder")]
    public async Task<IActionResult> Responder(Guid vidaId, Guid id, ResponderTransferenciaRequest dados, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        return ResponderResultado(await transferencias.ResponderAsync(usuario, vidaId, id, dados.Aceitar == true, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancelar(Guid vidaId, Guid id, CancellationToken ct)
    {
        if (!IdentificarUsuario(out var usuario))
            return Unauthorized();

        return ResponderResultado(await transferencias.CancelarAsync(usuario, vidaId, id, ct));
    }

    private IActionResult ResponderResultado(ResultadoTransferencia resultado) => resultado switch
    {
        ResultadoTransferencia.Sucesso => NoContent(),
        ResultadoTransferencia.NaoEncontrada => NotFound(),
        ResultadoTransferencia.Conflito => Conflict(new { codigo = "TRANSFERENCIA_PENDENTE" }),
        ResultadoTransferencia.SemCapacidade => Conflict(new { codigo = "TRANSFERENCIA_LIMITE_ATINGIDO" }),
        ResultadoTransferencia.CapacidadeIndisponivel => StatusCode(503,
            new { codigo = "TRANSFERENCIA_CAPACIDADE_INDISPONIVEL" }),
        _ => throw new InvalidOperationException("Resultado de transferência desconhecido.")
    };

    private bool IdentificarUsuario(out Guid usuario) =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out usuario) && usuario != Guid.Empty;
}
