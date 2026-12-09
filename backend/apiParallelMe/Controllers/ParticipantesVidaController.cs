using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
namespace apiParallelMe.Controllers;
[ApiController, Authorize, Route("api/vidas/{vidaId:guid}/participantes")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ParticipantesVidaController(IParticipanteVidaService service):ControllerBase {
 private bool Usuario(out Guid id)=>Guid.TryParse(User.FindFirst("sub")?.Value,out id)&&id!=Guid.Empty;
 [HttpGet] public async Task<IActionResult> Listar(Guid vidaId,CancellationToken ct) { if(!Usuario(out var uid))return Unauthorized(); var r=await service.ListarAsync(uid,vidaId,ct);return r is null?NotFound():Ok(r); }
 [HttpPut("{participanteId:guid}/papel")] public async Task<IActionResult> AlterarPapel(Guid vidaId,Guid participanteId,[FromBody] AlterarPapelParticipanteVidaRequest dados,CancellationToken ct) { if(!Usuario(out var uid))return Unauthorized();return Responder(await service.AlterarPapelAsync(uid,vidaId,participanteId,dados,ct)); }
 [HttpDelete("{participanteId:guid}")] public async Task<IActionResult> Remover(Guid vidaId,Guid participanteId,CancellationToken ct) { if(!Usuario(out var uid))return Unauthorized();return Responder(await service.RemoverAsync(uid,vidaId,participanteId,ct)); }
 [HttpPost("sair")] public async Task<IActionResult> Sair(Guid vidaId,CancellationToken ct) { if(!Usuario(out var uid))return Unauthorized();return Responder(await service.SairAsync(uid,vidaId,ct)); }
 private IActionResult Responder(ResultadoOperacaoParticipanteVida r)=>r.Status switch { StatusOperacaoParticipanteVida.Sucesso=>NoContent(),StatusOperacaoParticipanteVida.NaoEncontrado=>NotFound(),StatusOperacaoParticipanteVida.NaoPermitida=>StatusCode(403,new{codigo="PARTICIPANTE_OPERACAO_NAO_PERMITIDA"}),StatusOperacaoParticipanteVida.Conflito=>Conflict(new{codigo="PARTICIPANTE_CONFLITO"}),_=>throw new InvalidOperationException() };
 [HttpGet("historico")] public async Task<IActionResult> Historico(Guid vidaId,[FromQuery] HistoricoParticipantesVidaFiltro filtro,CancellationToken ct) {if(!Usuario(out var uid))return Unauthorized();var r=await service.HistoricoAsync(uid,vidaId,filtro,ct);return r is null?NotFound():Ok(r);}
}
