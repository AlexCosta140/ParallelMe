using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Suporte;

public class ConteudoAjudaRequest
{
    [Required, RegularExpression("^(ARTIGO|TUTORIAL|FAQ)$")]
    public string TipoConteudo { get; init; } = "";

    [Required, StringLength(200)]
    public string Titulo { get; init; } = "";

    [StringLength(500)]
    public string? Resumo { get; init; }

    [Required, StringLength(50000)]
    public string Conteudo { get; init; } = "";

    [Range(1, short.MaxValue)]
    public short? CategoriaSuporteId { get; init; }

    [Range(0, short.MaxValue)]
    public short OrdemExibicao { get; init; }
}

public sealed class CriarArtigoAjudaRequest : ConteudoAjudaRequest
{
    [Required, StringLength(180), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$")]
    public string Slug { get; init; } = "";
}

public sealed class EditarArtigoAjudaRequest : ConteudoAjudaRequest
{
    [Range(1, int.MaxValue)]
    public int VersaoAtual { get; init; }
}

public sealed class PublicacaoAjudaRequest
{
    [Required, RegularExpression("^(RASCUNHO|PUBLICADO|ARQUIVADO)$")]
    public string StatusPublicacao { get; init; } = "";

    [Range(1, int.MaxValue)]
    public int VersaoAtual { get; init; }
}

public sealed record ArtigoEditorialResumo(Guid ArtigoId, string Slug, string TipoConteudo, string Titulo,
    string StatusPublicacao, int VersaoAtual, DateTime DataCriacao, DateTime? DataAlteracao);

public sealed record ArtigoEditorial(Guid ArtigoId, string Slug, string TipoConteudo, string Titulo, string? Resumo,
    string Conteudo, short? CategoriaSuporteId, short OrdemExibicao, string StatusPublicacao, int VersaoAtual,
    DateTime DataCriacao, DateTime? DataAlteracao, DateTime? DataPublicacao);

public sealed record RevisaoAjuda(int NumeroVersao, string TipoConteudo, string Titulo, string? Resumo,
    string Conteudo, short? CategoriaSuporteId, short? OrdemExibicao, string StatusPublicacao,
    Guid AlteradoPorUsuarioId, string? MotivoAlteracao, DateTime DataRegistro);

public enum ResultadoEditorial { Sucesso, Proibido, NaoEncontrado, Conflito, CategoriaInvalida, TransicaoInvalida }
