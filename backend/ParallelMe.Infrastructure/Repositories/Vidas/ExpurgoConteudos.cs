using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

public sealed class ExpurgoConteudos(ParallelMeDbContext db)
{
    public async Task ProcessarAsync(CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("EXEC vidas.usp_ExpurgarConteudosLixeira", ct);
        await transacao.CommitAsync(ct);
    }
}
