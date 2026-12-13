using ParallelMe.Application.DTOs.Suporte;

namespace ParallelMe.Application.Abstractions.Suporte;

public interface IEditorialSuporte
{
    Task<IReadOnlyList<ArtigoEditorialResumo>?> ListarAsync(Guid operador, string? status, int pagina, CancellationToken ct);
    Task<(ResultadoEditorial Resultado, ArtigoEditorial? Artigo)> ObterAsync(Guid operador, Guid id, CancellationToken ct);
    Task<(ResultadoEditorial Resultado, IReadOnlyList<RevisaoAjuda> Revisoes)> HistoricoAsync(
        Guid operador, Guid id, int pagina, CancellationToken ct);
    Task<(ResultadoEditorial Resultado, Guid Id)> CriarAsync(Guid operador, CriarArtigoAjudaRequest dados, CancellationToken ct);
    Task<ResultadoEditorial> EditarAsync(Guid operador, Guid id, EditarArtigoAjudaRequest dados, CancellationToken ct);
    Task<ResultadoEditorial> AlterarPublicacaoAsync(Guid operador, Guid id, PublicacaoAjudaRequest dados, CancellationToken ct);
}
