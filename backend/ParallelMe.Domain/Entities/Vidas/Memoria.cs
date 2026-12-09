namespace ParallelMe.Domain.Entities.Vidas;

public sealed class Memoria
{
    public Guid MemoriaId { get; init; }
    public Guid VidaId { get; init; }
    public Guid CriadoPorUsuarioId { get; init; }
    public Guid? CategoriaId { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string Conteudo { get; set; } = string.Empty;
    public byte Importancia { get; set; }
    public byte Origem { get; init; } = 1;
    public byte Visibilidade { get; set; }
    public byte StatusMemoria { get; init; } = 1;
    public byte? Classificacao { get; set; }
    public DateTime DataCriacao { get; init; }
    public DateTime? DataAlteracao { get; set; }
    public Guid? AlteradoPorUsuarioId { get; set; }
    public byte[] VersaoRegistro { get; init; } = [];
}
