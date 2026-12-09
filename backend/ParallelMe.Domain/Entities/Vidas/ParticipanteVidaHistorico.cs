namespace ParallelMe.Domain.Entities.Vidas;

public sealed class ParticipanteVidaHistorico
{
    public long ParticipanteHistoricoId { get; set; }
    public Guid VidaId { get; set; }
    public Guid? UsuarioAfetadoId { get; set; }
    public string? EmailAfetado { get; set; }
    public Guid? UsuarioResponsavelId { get; set; }
    public Guid? ConviteId { get; set; }
    public TipoEventoParticipanteVidaEnum TipoEvento { get; set; }
    public PapelParticipanteVidaEnum? PapelAnterior { get; set; }
    public PapelParticipanteVidaEnum? PapelNovo { get; set; }
    public string? DadosEvento { get; set; }
    public DateTime DataEvento { get; set; }
    public Guid? TransferenciaId { get; set; }
}
