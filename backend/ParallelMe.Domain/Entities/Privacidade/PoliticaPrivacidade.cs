namespace ParallelMe.Domain.Entities.Privacidade;

public class PoliticaPrivacidade
{
    public Guid PoliticaPrivacidadeId { get; private set; }

    public string TipoPolitica { get; private set; } = string.Empty;

    public string Codigo { get; private set; } = string.Empty;

    public string Versao { get; private set; } = string.Empty;

    public string Titulo { get; private set; } = string.Empty;

    public string Conteudo { get; private set; } = string.Empty;

    public byte[]? ConteudoHash { get; private set; }

    public string? URLPublica { get; private set; }

    public bool Obrigatoria { get; private set; }

    public DateTime? DataPublicacao { get; private set; }

    public DateTime? DataInicioVigencia { get; private set; }

    public DateTime? DataFimVigencia { get; private set; }

    public bool Ativa { get; private set; }

    public Guid? CriadoPorUsuarioId { get; private set; }

    public DateTime DataCriacao { get; private set; }

    private PoliticaPrivacidade()
    {
    }
}