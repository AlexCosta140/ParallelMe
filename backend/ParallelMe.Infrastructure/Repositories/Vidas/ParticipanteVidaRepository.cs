using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using S = ParallelMe.Application.DTOs.Vidas.StatusOperacaoParticipanteVida;
namespace ParallelMe.Infrastructure.Repositories.Vidas;
public sealed class ParticipanteVidaRepository(ParallelMeDbContext db):IParticipanteVidaRepository {
 private SegurancaVida Seguranca => new(db);
 public async Task<ParticipanteVidaListaResponse?> ListarAsync(Guid usuarioId,Guid vidaId,CancellationToken ct=default) {
  var elegiveis=Seguranca.Elegiveis(usuarioId);
  var rows=await (from autor in Seguranca.Participacoes(usuarioId)
    join v in db.Vidas.AsNoTracking() on autor.VidaId equals v.VidaId
    join p in db.ParticipantesVida.AsNoTracking() on v.VidaId equals p.VidaId
    join u in db.Usuarios.AsNoTracking() on p.UsuarioId equals u.UsuarioId
    where v.VidaId==vidaId && elegiveis.Any() && p.StatusParticipacao==StatusParticipacaoVidaEnum.Ativo && (v.StatusVida==StatusVidaEnum.Ativa || (v.StatusVida==StatusVidaEnum.Inativa && autor.Papel==PapelParticipanteVidaEnum.Proprietario))
    orderby p.Papel,u.Nome,u.Sobrenome,p.ParticipanteId
    select new ParticipanteVidaResponse(p.ParticipanteId,p.UsuarioId,u.Nome+" "+u.Sobrenome,u.FotoPerfilUrl,(byte)p.Papel,p.UsuarioId==usuarioId)).ToListAsync(ct);
  return rows.Count==0?null:new(rows);
 }
 public Task<ResultadoOperacaoParticipanteVida> AlterarPapelAsync(Guid usuarioId,Guid vidaId,Guid participanteId,AlterarPapelParticipanteVidaRequest dados,CancellationToken ct=default)=>Aplicar(usuarioId,vidaId,participanteId,dados.Papel,0,ct);
 public Task<ResultadoOperacaoParticipanteVida> RemoverAsync(Guid usuarioId,Guid vidaId,Guid participanteId,CancellationToken ct=default)=>Aplicar(usuarioId,vidaId,participanteId,0,1,ct);
 public Task<ResultadoOperacaoParticipanteVida> SairAsync(Guid usuarioId,Guid vidaId,CancellationToken ct=default)=>Aplicar(usuarioId,vidaId,null,0,2,ct);
 private async Task<ResultadoOperacaoParticipanteVida> Aplicar(Guid uid,Guid id,Guid? alvo,byte papel,int op,CancellationToken ct) {
  if(op==0 && papel is not (2 or 3)) return new(S.Conflito);
  Seguranca.ValidarTransacao();
  await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  if(!await Seguranca.BloquearUsuario(uid,ct))return new(S.NaoEncontrado);
  // Vida antes da leitura de participantes, evitando manter bloqueios de leitura sobre o alvo.
  var v=await Seguranca.BloquearVida(id,ct);
  if(v is null || v.StatusVida is not (StatusVidaEnum.Ativa or StatusVidaEnum.Inativa))return new(S.NaoEncontrado);
  var autor=await Seguranca.Participacoes(uid).SingleOrDefaultAsync(p=>p.VidaId==id,ct);
  if(autor is null)return new(S.NaoEncontrado);
  if(op!=2 && autor.Papel!=PapelParticipanteVidaEnum.Proprietario)return new(v.StatusVida==StatusVidaEnum.Ativa?S.NaoPermitida:S.NaoEncontrado);
  if(op!=2 && v.StatusVida!=StatusVidaEnum.Ativa)return new(S.Conflito);
  if(op==2 && autor.Papel==PapelParticipanteVidaEnum.Proprietario)return new(S.NaoPermitida);
  var p=op==2?autor:await db.ParticipantesVida.AsNoTracking().SingleOrDefaultAsync(x=>x.VidaId==id && x.ParticipanteId==alvo && x.StatusParticipacao==StatusParticipacaoVidaEnum.Ativo,ct);
  if(p is null)return new(S.NaoEncontrado);
  if(p.Papel==PapelParticipanteVidaEnum.Proprietario)return new(S.NaoPermitida);
  if(op==0 && (byte)p.Papel==papel){await tx.CommitAsync(ct);return new(S.Sucesso);}
  if(db.ChangeTracker.Entries<ParticipanteVida>().Any(e=>e.Entity.ParticipanteId==p.ParticipanteId))throw new InvalidOperationException("Participação já rastreada.");
  var agora=DateTime.UtcNow; agora=agora.AddTicks(-(agora.Ticks%TimeSpan.TicksPerMillisecond));
  var h=new ParticipanteVidaHistorico{VidaId=id,UsuarioAfetadoId=p.UsuarioId,UsuarioResponsavelId=uid,PapelAnterior=p.Papel,DataEvento=agora,TipoEvento=op==0?TipoEventoParticipanteVidaEnum.PapelAlterado:op==1?TipoEventoParticipanteVidaEnum.ParticipanteRemovido:TipoEventoParticipanteVidaEnum.SaidaVoluntaria};
  try {
   db.ParticipantesVida.Attach(p);p.DataAlteracao=agora;
   if(op==0){p.Papel=(PapelParticipanteVidaEnum)papel;h.PapelNovo=p.Papel;}else{p.StatusParticipacao=op==1?StatusParticipacaoVidaEnum.Removido:StatusParticipacaoVidaEnum.SaiuDaVida;p.DataSaida=agora;await RevogacaoTransferenciaVida.AplicarAsync(db,id,p.UsuarioId,uid,op==1?MotivoCancelamentoTransferenciaVidaEnum.DestinatarioRemovido:MotivoCancelamentoTransferenciaVidaEnum.SaidaVoluntariaDestinatario,agora,ct);}
   db.ParticipantesVidaHistorico.Add(h);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return new(S.Sucesso);
  }catch(DbUpdateConcurrencyException){return new(S.Conflito);}finally{db.Entry(p).State=EntityState.Detached;db.Entry(h).State=EntityState.Detached;}
 }
 public async Task<HistoricoParticipantesVidaResponse?> HistoricoAsync(Guid usuarioId, Guid vidaId, HistoricoParticipantesVidaFiltro filtro, CancellationToken ct = default) {
 Seguranca.ValidarTransacao();
 await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
 if(!await Seguranca.BloquearUsuario(usuarioId,ct))return null;
 var vida=await Seguranca.BloquearVida(vidaId,ct);
 if(vida is null || vida.StatusVida is not (StatusVidaEnum.Ativa or StatusVidaEnum.Inativa))return null;
 if(!await Seguranca.Participacoes(usuarioId).AnyAsync(p=>p.VidaId==vidaId && p.Papel==PapelParticipanteVidaEnum.Proprietario,ct))return null;
 var q=db.ParticipantesVidaHistorico.AsNoTracking().Where(h=>h.VidaId==vidaId);
 if(filtro.TipoEvento.HasValue)q=q.Where(h=>(byte)h.TipoEvento==filtro.TipoEvento.Value);
 if(filtro.UsuarioAfetadoId.HasValue)q=q.Where(h=>h.UsuarioAfetadoId==filtro.UsuarioAfetadoId);
 if(filtro.De.HasValue)q=q.Where(h=>h.DataEvento>=filtro.De.Value);
 if(filtro.Ate.HasValue)q=q.Where(h=>h.DataEvento<=filtro.Ate.Value);
 var total=await q.CountAsync(ct);
 var eventos=await q.OrderByDescending(h=>h.DataEvento).ThenByDescending(h=>h.ParticipanteHistoricoId).Skip((filtro.Pagina-1)*filtro.TamanhoPagina).Take(filtro.TamanhoPagina).Select(h=>new EventoParticipanteVidaResponse(h.ParticipanteHistoricoId,(byte)h.TipoEvento,h.UsuarioAfetadoId,h.EmailAfetado,h.UsuarioResponsavelId,h.ConviteId,h.TransferenciaId,(byte?)h.PapelAnterior,(byte?)h.PapelNovo,h.DataEvento)).ToListAsync(ct);
 await tx.CommitAsync(ct);return new(filtro.Pagina,filtro.TamanhoPagina,total,eventos);
 }
}
