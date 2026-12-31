using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Vidas;

public sealed class MemoriaRequest
{
    [Required, StringLength(200)]
    public string Titulo { get; init; } = "";

    [Required, StringLength(50_000)]
    public string Conteudo { get; init; } = "";

    public Guid? CategoriaId { get; init; }
    [Range(1, 3)]
    public byte Importancia { get; init; } = 2;
    public bool Privada { get; init; }

    [Range(1, 5)]
    public byte Classificacao { get; init; }

    [MinLength(8), MaxLength(8)]
    public byte[]? VersaoRegistro { get; init; }
}

public sealed record MemoriaResponse(Guid MemoriaId, Guid? CategoriaId,
    Guid CriadoPorUsuarioId, string Titulo, string Conteudo, byte Importancia, byte Origem,
    byte Visibilidade, byte? Classificacao, DateTime DataCriacao, DateTime? DataAlteracao,
    byte[] VersaoRegistro);

public sealed record MemoriaVersaoResponse(int Versao, string Titulo, string Conteudo,
    Guid? CategoriaId, byte Importancia, byte Origem, byte Visibilidade,
    byte? Classificacao, Guid AlteradoPorUsuarioId, DateTime DataRegistro);

public sealed record MemoriasFiltro(string? Busca, Guid? Categoria, DateOnly? De, DateOnly? Ate, byte? Importancia);

public enum ResultadoGravacaoMemoria { Sucesso, NaoEncontrada, Proibida, CategoriaInvalida, Conflito }

public sealed record SugestaoMemoriaResponse(Guid SugestaoMemoriaId, string TituloSugerido,
    string ConteudoSugerido, Guid? CategoriaSugeridaId, byte ImportanciaSugerida, DateTime DataCriacao);

public sealed class DecisaoSugestaoMemoriaRequest
{
    [Required]
    public bool? Aprovar { get; init; }

    [Range(1, 5)]
    public byte? Classificacao { get; init; }

    [StringLength(500)]
    public string? MotivoRejeicao { get; init; }
}
