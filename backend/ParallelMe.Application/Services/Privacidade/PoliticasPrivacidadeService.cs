using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.DTOs.Privacidade;

namespace ParallelMe.Application.Services.Privacidade;

public class PoliticasPrivacidadeService : IPoliticasPrivacidadeService
{
    private readonly IPoliticaPrivacidadeRepository _repository;

    public PoliticasPrivacidadeService(
        IPoliticaPrivacidadeRepository repository)
    {
        _repository = repository;
    }

    public async Task<IReadOnlyList<PoliticaObrigatoriaResponse>>
        ObterObrigatoriasVigentesAsync(
            CancellationToken cancellationToken = default)
    {
        var dataReferenciaUtc = DateTime.UtcNow;

        var politicas = await _repository.ObterObrigatoriasVigentesAsync(
            dataReferenciaUtc,
            cancellationToken);

        return politicas
            .Select(p => new PoliticaObrigatoriaResponse(
                p.PoliticaPrivacidadeId,
                p.TipoPolitica,
                p.Codigo,
                p.Versao,
                p.Titulo,
                p.Conteudo,
                p.URLPublica,
                p.Obrigatoria))
            .ToList();
    }
}