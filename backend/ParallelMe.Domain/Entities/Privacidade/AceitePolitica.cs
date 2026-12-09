
namespace ParallelMe.Domain.Entities.Privacidade;

public class AceitePolitica
{
    public Guid AceitePoliticaId { get; private set; }

    public Guid UsuarioId { get; private set; }

    public Guid PoliticaPrivacidadeId { get; private set; }

    public bool Aceito { get; private set; }

    public DateTime DataResposta { get; private set; }

    public string Origem { get; private set; } = string.Empty;

    public string? VersaoAplicativo { get; private set; }

    public byte[]? TextoApresentadoHash { get; private set; }

    public byte[]? EnderecoIPHash { get; private set; }

    private AceitePolitica()
    {
    }

    public static AceitePolitica Registrar(
        Guid usuarioId,
        Guid politicaPrivacidadeId,
        bool aceito,
        string origem,
        string? versaoAplicativo,
        byte[]? textoApresentadoHash,
        byte[]? enderecoIPHash)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("O usuário é obrigatório.");

        if (politicaPrivacidadeId == Guid.Empty)
            throw new ArgumentException("A política é obrigatória.");

        if (string.IsNullOrWhiteSpace(origem))
            throw new ArgumentException("A origem é obrigatória.");

        if (origem.Length > 30)
            throw new ArgumentException("A origem deve ter no máximo 30 caracteres.");

        if (versaoAplicativo?.Length > 40)
            throw new ArgumentException("A versão do aplicativo deve ter no máximo 40 caracteres.");

        if (textoApresentadoHash is { Length: not 32 })
            throw new ArgumentException("O hash do texto deve possuir 32 bytes.");

        if (enderecoIPHash is { Length: not 32 })
            throw new ArgumentException("O hash do endereço IP deve possuir 32 bytes.");

        return new AceitePolitica
        {
            AceitePoliticaId = Guid.NewGuid(),
            UsuarioId = usuarioId,
            PoliticaPrivacidadeId = politicaPrivacidadeId,
            Aceito = aceito,
            DataResposta = DateTime.UtcNow,
            Origem = origem,
            VersaoAplicativo = versaoAplicativo,
            TextoApresentadoHash = textoApresentadoHash,
            EnderecoIPHash = enderecoIPHash
        };
    }
}
