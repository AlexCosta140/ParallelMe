namespace ParallelMe.Domain.Entities.Vidas;

public sealed class ConviteVida
{
    public Guid ConviteId { get; set; }
    public Guid VidaId { get; set; }
    public string EmailDestino { get; set; } = "";
    public string EmailDestinoNormalizado { get; set; } = "";
    public Guid? UsuarioConvidadoId { get; set; }
    public PapelParticipanteVidaEnum PapelConvidado { get; set; }
    public byte[] TokenHash { get; set; } = Array.Empty<byte>();
    public Guid ConvidadoPorUsuarioId { get; set; }
    public StatusConviteVidaEnum StatusConvite { get; set; } = StatusConviteVidaEnum.Pendente;
    public DateTime DataCriacao { get; set; }
    public DateTime DataExpiracao { get; set; }
    public DateTime? DataResposta { get; set; }
    public DateTime? DataRevogacao { get; set; }
    public DateTime DataUltimoEnvio { get; set; }
}
