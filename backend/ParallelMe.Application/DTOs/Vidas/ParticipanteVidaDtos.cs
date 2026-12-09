using System.Text.Json.Serialization;
namespace ParallelMe.Application.DTOs.Vidas;
public sealed record ParticipanteVidaResponse(Guid ParticipanteId, Guid UsuarioId, string NomeExibicao, string? FotoPerfilUrl, byte Papel, bool EhUsuarioAtual);
public sealed record ParticipanteVidaListaResponse(IReadOnlyList<ParticipanteVidaResponse> Participantes);
public sealed record AlterarPapelParticipanteVidaRequest { [JsonRequired] public byte Papel { get; init; } }
public enum StatusOperacaoParticipanteVida { Sucesso, NaoEncontrado, NaoPermitida, Conflito }
public sealed record ResultadoOperacaoParticipanteVida(StatusOperacaoParticipanteVida Status);

public sealed record HistoricoParticipantesVidaFiltro(int Pagina=1,int TamanhoPagina=20,byte? TipoEvento=null,Guid? UsuarioAfetadoId=null,DateTime? De=null,DateTime? Ate=null);
public sealed record EventoParticipanteVidaResponse(long ParticipanteHistoricoId,byte TipoEvento,Guid? UsuarioAfetadoId,string? EmailAfetado,Guid? UsuarioResponsavelId,Guid? ConviteId,Guid? TransferenciaId,byte? PapelAnterior,byte? PapelNovo,DateTime DataEvento);
public sealed record HistoricoParticipantesVidaResponse(int Pagina,int TamanhoPagina,int Total,IReadOnlyList<EventoParticipanteVidaResponse> Eventos);
