namespace ParallelMe.Domain.Entities.Usuarios;
public sealed class ProgressoOnboarding
{
    public Guid ProgressoOnboardingId { get; set; }
    public Guid UsuarioId { get; set; }
    public int EtapaOnboardingId { get; set; }
    public string Status { get; set; } = "NAO_INICIADA";
    public DateTime? DataInicio { get; set; }
    public DateTime? DataConclusao { get; set; }
    public DateTime? DataIgnorada { get; set; }
    public DateTime? DataReabertura { get; set; }
    public short QuantidadeReaberturas { get; set; }
    public string? DadosProgresso { get; set; }
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
}
