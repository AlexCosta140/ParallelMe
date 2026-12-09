using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
namespace apiParallelMe.Controllers;
[ApiController]
[Authorize]
[Route("api/vidas")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class VidasController(IVidaService service): ControllerBase {
 private bool Usuario(out Guid id)=>Guid.TryParse(User.FindFirst("sub")?.Value,out id)&&id!=Guid.Empty;
 [HttpGet]
 public async Task<IActionResult> Listar([FromQuery] bool somenteProprias=false,[FromQuery] bool somenteCompartilhadas=false,[FromQuery] bool incluirInativas=false,[FromQuery] Guid? categoriaVidaId=null,CancellationToken ct=default) {
  if(!Usuario(out var uid)) return Unauthorized();
  var r=await service.ListarAsync(uid,new(somenteProprias,somenteCompartilhadas,incluirInativas,categoriaVidaId),ct); return r is null?NotFound():Ok(r);
 }
 [HttpGet("{id:guid}")]
 public async Task<IActionResult> Obter(Guid id,CancellationToken ct) {
  if(!Usuario(out var uid)) return Unauthorized();
  var r=await service.ObterAsync(uid,id,ct); return r is null?NotFound():Ok(r);
 }
 [HttpPost]
 public async Task<IActionResult> Criar([FromBody] VidaRequest dados,CancellationToken ct) {
  if(!Usuario(out var uid)) return Unauthorized();
  var r=await service.CriarAsync(uid,dados,ct);
  return r.Status switch {
   StatusCriacaoVida.Sucesso=>r.Id is Guid criado && criado != Guid.Empty
    ? CreatedAtAction(nameof(Obter),new{id=criado},new{vidaId=criado})
    : throw new InvalidOperationException("Resultado sem identificador válido."),
   StatusCriacaoVida.NaoEncontrado=>NotFound(),
   StatusCriacaoVida.CategoriaIndisponivel=>Conflict(new{codigo="VIDA_CATEGORIA_INDISPONIVEL"}),
   StatusCriacaoVida.LimiteAtingido=>Conflict(new{codigo="VIDA_LIMITE_ATINGIDO"}),
   StatusCriacaoVida.CapacidadeIndisponivel=>StatusCode(503,new{codigo="VIDA_CAPACIDADE_INDISPONIVEL"}),
   _=>throw new InvalidOperationException("Resultado desconhecido.")
  };
 }
 [HttpPut("{id:guid}")]
 public async Task<IActionResult> Editar(Guid id,[FromBody] VidaEdicaoRequest dados,CancellationToken ct) {
  if(!Usuario(out var uid)) return Unauthorized();
  var r=await service.EditarAsync(uid,id,dados,ct);
  return r.Status switch {
   StatusEdicaoVida.Sucesso=>Ok(r.Vida ?? throw new InvalidOperationException("Resultado sem vida.")),
   StatusEdicaoVida.NaoEncontrado=>NotFound(),
   StatusEdicaoVida.NaoPermitida=>StatusCode(403,new{codigo="VIDA_EDICAO_NAO_PERMITIDA"}),
   StatusEdicaoVida.Inativa=>Conflict(new{codigo="VIDA_INATIVA"}),
   StatusEdicaoVida.CategoriaIndisponivel=>Conflict(new{codigo="VIDA_CATEGORIA_INDISPONIVEL"}),
   StatusEdicaoVida.VersaoDesatualizada=>Conflict(new{codigo="VIDA_VERSAO_DESATUALIZADA"}),
   _=>throw new InvalidOperationException("Resultado desconhecido.")
  };
 }

 [HttpPost("{id:guid}/solicitar-exclusao")]
 public async Task<IActionResult> SolicitarExclusao(Guid id,[FromBody] VidaExclusaoRequest dados,CancellationToken ct){if(!Usuario(out var uid))return Unauthorized();var r=await service.SolicitarExclusaoAsync(uid,id,dados,ct);return r.Status switch {
 StatusExclusaoVida.Sucesso=>Ok(r.Vida ?? throw new InvalidOperationException("Resultado sem vida.")),StatusExclusaoVida.NaoEncontrado=>NotFound(),StatusExclusaoVida.NaoPermitida=>StatusCode(403,new{codigo="VIDA_EXCLUSAO_NAO_PERMITIDA"}),StatusExclusaoVida.NomeInvalido=>Conflict(new{codigo="VIDA_NOME_CONFIRMACAO_INVALIDO"}),StatusExclusaoVida.VersaoDesatualizada=>Conflict(new{codigo="VIDA_VERSAO_DESATUALIZADA"}),StatusExclusaoVida.JaSolicitada=>Conflict(new{codigo="VIDA_EXCLUSAO_JA_SOLICITADA"}),_=>throw new InvalidOperationException("Resultado desconhecido.")};}
 [HttpGet("lixeira")]
 public async Task<IActionResult> ListarLixeira(CancellationToken ct){if(!Usuario(out var uid))return Unauthorized();var r=await service.ListarLixeiraAsync(uid,ct);return r is null?NotFound():Ok(r);}
 [HttpGet("lixeira/{id:guid}")]
 public async Task<IActionResult> ObterLixeira(Guid id,CancellationToken ct){if(!Usuario(out var uid))return Unauthorized();var r=await service.ObterLixeiraAsync(uid,id,ct);return r is null?NotFound():Ok(r);}
 [HttpPost("{id:guid}/recuperar")]
 public async Task<IActionResult> Recuperar(Guid id,[FromBody] VidaRecuperacaoRequest dados,CancellationToken ct){if(!Usuario(out var uid))return Unauthorized();var r=await service.RecuperarAsync(uid,id,dados,ct);return r.Status switch {
 StatusRecuperacaoVida.Sucesso=>Ok(r.Vida ?? throw new InvalidOperationException("Resultado sem vida.")),StatusRecuperacaoVida.NaoEncontrado=>NotFound(),StatusRecuperacaoVida.NaoPermitida=>Conflict(new{codigo="VIDA_RECUPERACAO_NAO_PERMITIDA"}),StatusRecuperacaoVida.PrazoExpirado=>Conflict(new{codigo="VIDA_PRAZO_RECUPERACAO_EXPIRADO"}),StatusRecuperacaoVida.VersaoDesatualizada=>Conflict(new{codigo="VIDA_VERSAO_DESATUALIZADA"}),StatusRecuperacaoVida.LimiteAtingido=>Conflict(new{codigo="VIDA_LIMITE_ATINGIDO"}),StatusRecuperacaoVida.CapacidadeIndisponivel=>StatusCode(503,new{codigo="VIDA_CAPACIDADE_INDISPONIVEL"}),_=>throw new InvalidOperationException("Resultado desconhecido.")};}

 [HttpGet("capacidade")]
 public async Task<IActionResult> Capacidade(CancellationToken ct){if(!Usuario(out var uid))return Unauthorized();var r=await service.ObterCapacidadeAsync(uid,ct);return r is null?NotFound():r.Disponivel?Ok(r):StatusCode(503,new{codigo="VIDA_CAPACIDADE_INDISPONIVEL"});}
 [HttpPost("{id:guid}/inativar")]
 public Task<IActionResult> Inativar(Guid id,[FromBody] VidaAtivacaoRequest dados,CancellationToken ct)=>AlterarAtivacao(id,dados,false,ct);
 [HttpPost("{id:guid}/reativar")]
 public Task<IActionResult> Reativar(Guid id,[FromBody] VidaAtivacaoRequest dados,CancellationToken ct)=>AlterarAtivacao(id,dados,true,ct);
 private async Task<IActionResult> AlterarAtivacao(Guid id,VidaAtivacaoRequest dados,bool ativar,CancellationToken ct){if(!Usuario(out var uid))return Unauthorized();var r=ativar?await service.ReativarAsync(uid,id,dados,ct):await service.InativarAsync(uid,id,dados,ct);var codigo=ativar?"VIDA_REATIVACAO_NAO_PERMITIDA":"VIDA_INATIVACAO_NAO_PERMITIDA";return r.Status switch {StatusAtivacaoVida.Sucesso=>Ok(r.Vida ?? throw new InvalidOperationException("Resultado sem vida.")),StatusAtivacaoVida.NaoEncontrado=>NotFound(),StatusAtivacaoVida.NaoPermitida=>StatusCode(403,new{codigo}),StatusAtivacaoVida.EstadoInvalido=>Conflict(new{codigo}),StatusAtivacaoVida.VersaoDesatualizada=>Conflict(new{codigo="VIDA_VERSAO_DESATUALIZADA"}),StatusAtivacaoVida.LimiteAtingido=>Conflict(new{codigo="VIDA_LIMITE_ATINGIDO"}),StatusAtivacaoVida.CapacidadeIndisponivel=>StatusCode(503,new{codigo="VIDA_CAPACIDADE_INDISPONIVEL"}),_=>throw new InvalidOperationException()};}
}
