namespace ParallelMe.Domain.Entities.Usuarios;
public sealed class EtapaOnboarding
{
    public int EtapaOnboardingId { get; set; }
    public string Codigo { get; set; } = "";
    public string Nome { get; set; } = "";
    public string? Descricao { get; set; }
    public string? Conteudo { get; set; }
    public string Versao { get; set; } = "1.0";
    public short OrdemExibicao { get; set; }
    public bool Obrigatoria { get; set; }
    public bool PermitePular { get; set; }
    public bool Ativa { get; set; }
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
}
