namespace ParallelMe.Domain.Entities.Vidas;

public sealed class ParticipanteVida
{
    public Guid ParticipanteId { get; set; }
    public Guid VidaId { get; set; }
    public Guid UsuarioId { get; set; }
    public PapelParticipanteVidaEnum Papel { get; set; }
    public StatusParticipacaoVidaEnum StatusParticipacao { get; set; } = StatusParticipacaoVidaEnum.Ativo;
    public DateTime DataEntrada { get; set; }
    public Guid? AdicionadoPorUsuarioId { get; set; }
    public DateTime? DataAlteracao { get; set; }
    public DateTime? DataSaida { get; set; }
}
