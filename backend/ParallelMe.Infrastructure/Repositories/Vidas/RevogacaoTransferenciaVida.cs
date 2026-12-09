using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
namespace ParallelMe.Infrastructure.Repositories.Vidas;
internal static class RevogacaoTransferenciaVida {
 internal static async Task AplicarAsync(ParallelMeDbContext db,Guid vidaId,Guid? destinatario,Guid responsavel,MotivoCancelamentoTransferenciaVidaEnum motivo,DateTime agora,CancellationToken ct) {
  var rows=await db.TransferenciasPropriedade.AsNoTracking().Where(t=>t.VidaId==vidaId && t.StatusTransferencia==StatusTransferenciaVidaEnum.Pendente && (destinatario==null || t.DestinatarioUsuarioId==destinatario)).ToListAsync(ct);
  foreach(var t in rows){
   var expirada=t.DataExpiracao<=agora;
   var status=expirada?StatusTransferenciaVidaEnum.Expirada:StatusTransferenciaVidaEnum.Revogada;
   DateTime? cancelamento=expirada?null:agora; MotivoCancelamentoTransferenciaVidaEnum? m=expirada?null:motivo;
   var n=await db.TransferenciasPropriedade.Where(x=>x.TransferenciaId==t.TransferenciaId && x.StatusTransferencia==StatusTransferenciaVidaEnum.Pendente).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusTransferencia,status).SetProperty(x=>x.DataCancelamento,cancelamento).SetProperty(x=>x.MotivoCancelamento,m),ct);
   if(n!=1)throw new DbUpdateConcurrencyException();
   if(expirada)continue;
   var h=new ParticipanteVidaHistorico{VidaId=vidaId,TransferenciaId=t.TransferenciaId,UsuarioAfetadoId=t.DestinatarioUsuarioId,UsuarioResponsavelId=responsavel,TipoEvento=TipoEventoParticipanteVidaEnum.TransferenciaCancelada,DataEvento=agora,DadosEvento=System.Text.Json.JsonSerializer.Serialize(new{motivo=(byte)motivo})};
   await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO vidas.ParticipantesHistorico (VidaId,TransferenciaId,UsuarioAfetadoId,UsuarioResponsavelId,TipoEvento,DataEvento,DadosEvento) VALUES ({h.VidaId},{h.TransferenciaId},{h.UsuarioAfetadoId},{h.UsuarioResponsavelId},{(byte)h.TipoEvento},{h.DataEvento},{h.DadosEvento})",ct);
  }
 }
}
