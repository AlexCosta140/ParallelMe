using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Vidas;

public sealed class HistoriaRequest
{
    [Required, StringLength(200)]
    public string Titulo { get; init; } = "";

    [Required, StringLength(50_000)]
    public string Conteudo { get; init; } = "";

    public Guid? CategoriaHistoriaId { get; init; }
    public DateOnly? DataAcontecimento { get; init; }
    public bool Privada { get; init; }

    [Range(1, 5)]
    public byte Classificacao { get; init; }

    [MinLength(8), MaxLength(8)]
    public byte[]? VersaoRegistro { get; init; }
}

public sealed record HistoriaResponse(Guid HistoriaId, Guid? CategoriaHistoriaId,
    Guid CriadoPorUsuarioId, string Titulo, string Conteudo, DateOnly? DataAcontecimento,
    byte Visibilidade, byte? Classificacao, DateTime DataCriacao, DateTime? DataAlteracao,
    byte[] VersaoRegistro);

public sealed record HistoriaVersaoResponse(int Versao, string Titulo, string Conteudo,
    Guid? CategoriaHistoriaId, DateOnly? DataAcontecimento, byte Visibilidade,
    byte? Classificacao, Guid AlteradoPorUsuarioId, DateTime DataRegistro);

public sealed record HistoriasFiltro(string? Busca, Guid? Categoria, DateOnly? De, DateOnly? Ate);

public enum ResultadoGravacaoHistoria { Sucesso, NaoEncontrada, Proibida, CategoriaInvalida, Conflito }
