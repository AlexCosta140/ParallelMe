using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Vidas;
public sealed class ParticipanteVidaService(IParticipanteVidaRepository repo) : IParticipanteVidaService {
 private static void Validar(params Guid[] ids) { if(ids.Any(x=>x==Guid.Empty)) throw new DadosInvalidosException("Identificador inválido."); }
 public Task<ParticipanteVidaListaResponse?> ListarAsync(Guid usuarioId, Guid vidaId, CancellationToken ct=default) { Validar(usuarioId,vidaId); return repo.ListarAsync(usuarioId,vidaId,ct); }
 public Task<ResultadoOperacaoParticipanteVida> AlterarPapelAsync(Guid usuarioId,Guid vidaId,Guid participanteId,AlterarPapelParticipanteVidaRequest dados,CancellationToken ct=default) { Validar(usuarioId,vidaId,participanteId); if(dados is null || dados.Papel is not (2 or 3)) throw new DadosInvalidosException("Papel inválido."); return repo.AlterarPapelAsync(usuarioId,vidaId,participanteId,dados,ct); }
 public Task<ResultadoOperacaoParticipanteVida> RemoverAsync(Guid usuarioId,Guid vidaId,Guid participanteId,CancellationToken ct=default) { Validar(usuarioId,vidaId,participanteId); return repo.RemoverAsync(usuarioId,vidaId,participanteId,ct); }
 public Task<ResultadoOperacaoParticipanteVida> SairAsync(Guid usuarioId,Guid vidaId,CancellationToken ct=default) { Validar(usuarioId,vidaId); return repo.SairAsync(usuarioId,vidaId,ct); }
 public Task<HistoricoParticipantesVidaResponse?> HistoricoAsync(Guid usuarioId, Guid vidaId, HistoricoParticipantesVidaFiltro filtro, CancellationToken ct = default) {
 Validar(usuarioId,vidaId);
 if(filtro is null || filtro.Pagina<1 || filtro.TamanhoPagina is <1 or >100 || (long)(filtro.Pagina-1)*filtro.TamanhoPagina>int.MaxValue || filtro.TipoEvento is <1 or >14 || filtro.UsuarioAfetadoId==Guid.Empty || filtro.De>filtro.Ate) throw new DadosInvalidosException("Filtro de histórico inválido.");
 return repo.HistoricoAsync(usuarioId,vidaId,filtro,ct);
 }
}
