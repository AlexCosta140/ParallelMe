using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

internal static class VidasSemAssinatura
{
    // Executado dentro da transação comercial com bloqueio da conta já adquirido.
    internal static async Task InativarAsync(ParallelMeDbContext db, Guid usuario, DateTime agora, CancellationToken ct)
    {
        var vidas = await db.ParticipantesVida.AsNoTracking().Where(p => p.UsuarioId == usuario &&
            p.Papel == PapelParticipanteVidaEnum.Proprietario && p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo)
            .Select(p => p.VidaId).OrderBy(id => id).ToListAsync(ct);
        var seguranca = new SegurancaVida(db);
        foreach (var vida in vidas)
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
