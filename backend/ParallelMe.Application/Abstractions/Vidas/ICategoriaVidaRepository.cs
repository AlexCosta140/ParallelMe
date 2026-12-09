using ParallelMe.Application.DTOs.Vidas;
namespace ParallelMe.Application.Abstractions.Vidas;
public interface ICategoriaVidaRepository
{
 Task<IReadOnlyList<CategoriaVidaResponse>?> ListarAsync(Guid usuarioId, bool incluirInativas, CancellationToken ct = default);
 Task<CategoriaVidaResponse?> ObterAsync(Guid usuarioId, Guid id, CancellationToken ct = default);
 Task<ResultadoCategoria> AplicarAsync(Guid usuarioId, Guid id, OperacaoCategoria operacao, CategoriaVidaRequest? dados, CancellationToken ct = default);
}
