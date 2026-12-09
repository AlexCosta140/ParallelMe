using ParallelMe.Application.DTOs.Vidas;
namespace ParallelMe.Application.Abstractions.Vidas;
public interface IParticipanteVidaRepository {
 Task<ParticipanteVidaListaResponse?> ListarAsync(Guid usuarioId, Guid vidaId, CancellationToken ct = default);
 Task<ResultadoOperacaoParticipanteVida> AlterarPapelAsync(Guid usuarioId, Guid vidaId, Guid participanteId, AlterarPapelParticipanteVidaRequest dados, CancellationToken ct = default);
 Task<ResultadoOperacaoParticipanteVida> RemoverAsync(Guid usuarioId, Guid vidaId, Guid participanteId, CancellationToken ct = default);
 Task<ResultadoOperacaoParticipanteVida> SairAsync(Guid usuarioId, Guid vidaId, CancellationToken ct = default);
 Task<HistoricoParticipantesVidaResponse?> HistoricoAsync(Guid usuarioId, Guid vidaId, HistoricoParticipantesVidaFiltro filtro, CancellationToken ct = default);
}
