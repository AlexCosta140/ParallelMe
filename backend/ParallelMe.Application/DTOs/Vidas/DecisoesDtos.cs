using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Vidas;

public sealed class BifurcacaoRequest
{
    [Required, StringLength(200)]
    public string Titulo { get; init; } = "";

    [Required, StringLength(4000)]
    public string Decisao { get; init; } = "";
}

public sealed class AlternativaRequest
{
    [Required, StringLength(200)]
    public string Titulo { get; init; } = "";

    [Required, StringLength(4000)]
    public string Consequencia { get; init; } = "";

    [Range(3, 5)]
    public byte Classificacao { get; init; }
}

public sealed class MissaoRequest
{
    [Required, StringLength(200)]
    public string Titulo { get; init; } = "";

    [Required, StringLength(4000)]
    public string AcaoPlanejada { get; init; } = "";

    public DateOnly? Prazo { get; init; }
    public Guid? AlternativaOrigemId { get; init; }
}

public sealed class AlterarStatusMissaoRequest
{
    [Range(1, 4)]
    public byte StatusMissao { get; init; }

    [Required, MinLength(8), MaxLength(8)]
    public byte[] VersaoRegistro { get; init; } = [];
}

public sealed record BifurcacaoResponse(Guid BifurcacaoId, string Titulo, string Decisao,
    byte Classificacao, DateTime DataCriacao, byte[] VersaoRegistro);
public sealed record AlternativaResponse(Guid AlternativaId, string Titulo, string Consequencia,
    byte Classificacao, DateTime DataCriacao, byte[] VersaoRegistro);
public sealed record MissaoResponse(Guid MissaoId, Guid? AlternativaOrigemId, string Titulo,
    string AcaoPlanejada, DateOnly? Prazo, byte StatusMissao, DateTime DataCriacao,
    DateTime? DataConclusao, byte[] VersaoRegistro);
public enum ResultadoDecisao { Sucesso, NaoEncontrado, Proibido, Conflito, TransicaoInvalida }
