using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Privacidade;

public class PoliticaPrivacidadeRepository
    : IPoliticaPrivacidadeRepository
{
    private readonly ParallelMeDbContext _context;

    public PoliticaPrivacidadeRepository(
        ParallelMeDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<PoliticaPrivacidade>>
        ObterObrigatoriasVigentesAsync(
            DateTime dataReferenciaUtc,
            CancellationToken cancellationToken = default)
    {
        return await Vigentes(_context, dataReferenciaUtc)
            .Where(p => p.Obrigatoria)
            .OrderBy(p => p.TipoPolitica)
            .ThenBy(p => p.Codigo)
            .ToListAsync(cancellationToken);
    }

    internal static IQueryable<PoliticaPrivacidade> Vigentes(ParallelMeDbContext context, DateTime referenciaUtc)
        => context.PoliticasPrivacidade.AsNoTracking().Where(p =>
            p.Ativa && p.DataPublicacao != null && p.DataPublicacao <= referenciaUtc &&
            (p.DataInicioVigencia == null || p.DataInicioVigencia <= referenciaUtc) &&
            (p.DataFimVigencia == null || p.DataFimVigencia > referenciaUtc));

    public async Task AdicionarAceiteAsync(
        AceitePolitica aceite,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(aceite);

        await _context.AceitesPoliticas.AddAsync(
            aceite,
            cancellationToken);
    }
}