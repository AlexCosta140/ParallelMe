namespace ParallelMe.Domain.Entities.Vidas;

public sealed class Vida
{
    public Guid VidaId { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public string? ImagemCapaUrl { get; set; }
    public string? Icone { get; set; }
    public string? Cor { get; set; }
    public StatusVidaEnum StatusVida { get; set; } = StatusVidaEnum.Ativa;
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
    public DateTime? DataInativacao { get; set; }
    public DateTime? SolicitacaoExclusaoEm { get; set; }
    public DateTime? ExclusaoDefinitivaPrevistaEm { get; set; }
    public Guid? ExclusaoSolicitadaPorUsuarioId { get; set; }
    public Guid? CategoriaVidaId { get; set; }
    public byte[] VersaoRegistro { get; set; } = Array.Empty<byte>();
}
