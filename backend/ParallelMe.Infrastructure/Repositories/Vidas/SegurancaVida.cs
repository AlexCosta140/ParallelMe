using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
namespace ParallelMe.Infrastructure.Repositories.Vidas;
internal sealed class SegurancaVida(ParallelMeDbContext db) {
 internal IQueryable<Usuario> Elegiveis(Guid id) {
  var agora=DateTime.UtcNow;
  return db.Usuarios.Where(u=>u.UsuarioId==id && u.StatusConta==StatusContaEnum.Ativa && u.EmailConfirmado && (u.BloqueadoAte==null || u.BloqueadoAte<=agora) && u.Credencial!=null && !u.Credencial.ExigirTrocaSenha);
 }
 internal IQueryable<ParticipanteVida> Participacoes(Guid id) => db.ParticipantesVida.AsNoTracking().Where(p=>p.UsuarioId==id && p.StatusParticipacao==StatusParticipacaoVidaEnum.Ativo);
 internal void ValidarTransacao(){if(db.ChangeTracker.HasChanges() || db.Database.CurrentTransaction!=null || System.Transactions.Transaction.Current!=null) throw new InvalidOperationException("Operação requer transação própria e contexto sem alterações pendentes.");}
 internal async Task<bool> BloquearUsuario(Guid uid,CancellationToken ct){var u=await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {uid}").AsNoTracking().SingleOrDefaultAsync(ct);return u!=null && await Elegiveis(uid).AnyAsync(ct);}
 internal Task<Vida?> BloquearVida(Guid id,CancellationToken ct)=>db.Vidas.FromSqlInterpolated($"SELECT * FROM vidas.Vidas WITH (UPDLOCK, HOLDLOCK) WHERE VidaId = {id}").AsNoTracking().SingleOrDefaultAsync(ct);
}
