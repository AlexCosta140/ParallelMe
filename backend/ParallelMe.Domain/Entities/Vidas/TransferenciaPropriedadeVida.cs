namespace ParallelMe.Domain.Entities.Vidas;

public sealed class TransferenciaPropriedadeVida
{
    public Guid TransferenciaId { get; set; }
    public Guid VidaId { get; set; }
    public Guid ProprietarioAtualUsuarioId { get; set; }
    public Guid DestinatarioUsuarioId { get; set; }
    public DestinoProprietarioTransferenciaEnum DestinoProprietarioAtual { get; set; }
    public StatusTransferenciaVidaEnum StatusTransferencia { get; set; } = StatusTransferenciaVidaEnum.Pendente;
    public DateTime DataCriacao { get; set; }
    public DateTime DataExpiracao { get; set; }
    public DateTime? DataResposta { get; set; }
    public DateTime? DataCancelamento { get; set; }
    public MotivoCancelamentoTransferenciaVidaEnum? MotivoCancelamento { get; set; }
}
