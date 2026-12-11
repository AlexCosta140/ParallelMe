using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

internal static class VidasSemAssinatura
{
    // Executado dentro da transação comercial com bloqueio da conta já adquirido.
    internal static Task InativarAsync(ParallelMeDbContext db, Guid usuario, DateTime agora, CancellationToken ct)
        => InativarExcedentesAsync(db, usuario, 0, agora, ct);

    internal static async Task InativarExcedentesAsync(ParallelMeDbContext db, Guid usuario, int limite, DateTime agora, CancellationToken ct)
    {
        var vidas = await (from p in db.ParticipantesVida.AsNoTracking()
                           join v in db.Vidas.AsNoTracking() on p.VidaId equals v.VidaId
                           where p.UsuarioId == usuario && p.Papel == PapelParticipanteVidaEnum.Proprietario &&
                               p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo && v.StatusVida == StatusVidaEnum.Ativa
                           orderby v.DataCriacao, v.VidaId
                           select v.VidaId).Skip(limite).ToListAsync(ct);
        var seguranca = new SegurancaVida(db);
        foreach (var vida in vidas.Order())
        {
            var registro = await seguranca.BloquearVida(vida, ct);
            if (registro?.StatusVida != StatusVidaEnum.Ativa)
                continue;

            await db.Vidas.Where(v => v.VidaId == vida).ExecuteUpdateAsync(s => s
                .SetProperty(v => v.StatusVida, StatusVidaEnum.Inativa)
                .SetProperty(v => v.DataInativacao, agora)
                .SetProperty(v => v.DataAlteracao, agora), ct);
            await RevogacaoTransferenciaVida.AplicarAsync(db, vida, null, usuario,
                MotivoCancelamentoTransferenciaVidaEnum.VidaInativada, agora, ct);
        }
    }
}
