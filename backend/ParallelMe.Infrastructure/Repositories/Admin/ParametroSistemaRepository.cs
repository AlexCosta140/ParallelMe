using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Admin;

public sealed class ParametroSistemaRepository(ParallelMeDbContext context) : IParametroSistemaRepository
{
    public async Task<IReadOnlyList<ParametroSistemaLeitura>> ObterAsync(
        IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default)
    {
        var lista = chaves.ToArray();
        try
        {
            return await context.ParametrosSistema.AsNoTracking()
                .Where(p => lista.Contains(p.Chave))
                .Select(p => new ParametroSistemaLeitura(p.Chave, p.TipoValor, p.Valor, p.Ativo))
                .ToListAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is SqlException or TimeoutException ||
            ex is InvalidOperationException { InnerException: SqlException or TimeoutException })
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ParametroSistemaIndisponivelException("Não foi possível consultar os parâmetros do sistema.", ex);
        }
    }
}
