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
        return await _context.PoliticasPrivacidade
            .AsNoTracking()
            .Where(p =>
                p.Ativa &&
                p.Obrigatoria &&
                p.DataPublicacao != null &&
                p.DataPublicacao <= dataReferenciaUtc &&
                (p.DataInicioVigencia == null ||
                 p.DataInicioVigencia <= dataReferenciaUtc) &&
                (p.DataFimVigencia == null ||
                 p.DataFimVigencia > dataReferenciaUtc))
            .OrderBy(p => p.TipoPolitica)
            .ThenBy(p => p.Codigo)
            .ToListAsync(cancellationToken);
    }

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