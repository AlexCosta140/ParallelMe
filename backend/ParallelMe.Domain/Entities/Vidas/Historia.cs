namespace ParallelMe.Domain.Entities.Vidas;

public sealed class Historia
{
    public Guid HistoriaId { get; init; }
    public Guid VidaId { get; init; }
    public Guid CriadoPorUsuarioId { get; init; }
    public Guid? CategoriaHistoriaId { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string Conteudo { get; set; } = string.Empty;
    public DateOnly? DataAcontecimento { get; set; }
    public byte Visibilidade { get; set; }
    public byte StatusHistoria { get; init; } = 1;
    public byte? Classificacao { get; set; }
    public DateTime DataCriacao { get; init; }
    public DateTime? DataAlteracao { get; set; }
    public Guid? AlteradoPorUsuarioId { get; set; }
    public byte[] VersaoRegistro { get; init; } = [];
}
