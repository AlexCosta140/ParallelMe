using ParallelMe.Application.DTOs.Vidas;
namespace ParallelMe.Application.Abstractions.Vidas;
public interface IVidaRepository {
 Task<VidaListaResponse?> ListarAsync(Guid usuarioId,VidaFiltro filtro,CancellationToken ct=default);
 Task<VidaResponse?> ObterAsync(Guid usuarioId,Guid id,CancellationToken ct=default);
 Task<ResultadoCriacaoVida> CriarAsync(Guid usuarioId,VidaRequest dados,CancellationToken ct=default);
 Task<ResultadoEdicaoVida> EditarAsync(Guid usuarioId,Guid id,VidaEdicaoRequest dados,CancellationToken ct=default);

 Task<ResultadoExclusaoVida> SolicitarExclusaoAsync(Guid usuarioId,Guid id,VidaExclusaoRequest dados,CancellationToken ct=default);
 Task<VidaLixeiraListaResponse?> ListarLixeiraAsync(Guid usuarioId,CancellationToken ct=default);
 Task<VidaLixeiraResponse?> ObterLixeiraAsync(Guid usuarioId,Guid id,CancellationToken ct=default);
 Task<ResultadoRecuperacaoVida> RecuperarAsync(Guid usuarioId,Guid id,VidaRecuperacaoRequest dados,CancellationToken ct=default);
 Task<VidaCapacidadeResponse?> ObterCapacidadeAsync(Guid usuarioId,CancellationToken ct=default);
 Task<ResultadoAtivacaoVida> InativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default);
 Task<ResultadoAtivacaoVida> ReativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default);
}
