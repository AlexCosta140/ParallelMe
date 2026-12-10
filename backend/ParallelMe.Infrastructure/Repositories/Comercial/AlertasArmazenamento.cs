using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed class AlertasArmazenamento(ParallelMeDbContext db, TimeProvider? relogio = null)
{
    public async Task ProcessarAsync(CancellationToken ct)
    {
        var agora = (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            EXEC armazenamento.usp_ProcessarAlertasCota @Agora = {agora}
            """, ct);
        await tx.CommitAsync(ct);
    }
}
