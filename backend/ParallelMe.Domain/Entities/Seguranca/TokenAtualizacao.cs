
namespace ParallelMe.Domain.Entities.Seguranca;

public class TokenAtualizacao
{
    public long TokenAtualizacaoId { get; private set; }

    public Guid SessaoId { get; private set; }

    public byte[] HashToken { get; private set; } = [];

    public long? TokenAnteriorId { get; private set; }

    public DateTime DataCriacao { get; private set; }

    public DateTime DataExpiracao { get; private set; }

    public DateTime? DataUtilizacao { get; private set; }

    public DateTime? DataRevogacao { get; private set; }

    public string? MotivoRevogacao { get; private set; }

    private TokenAtualizacao()
    {
    }

    public static TokenAtualizacao Criar(
        Guid sessaoId,
        byte[] hashToken,
        DateTime dataExpiracao,
        long? tokenAnteriorId = null)
    {
        if (sessaoId == Guid.Empty)
            throw new ArgumentException("O identificador da sessão é obrigatório.");

        if (hashToken is null || hashToken.Length != 32)
            throw new ArgumentException("O hash do token deve possuir 32 bytes.");

        if (tokenAnteriorId.HasValue && tokenAnteriorId.Value <= 0)
            throw new ArgumentException("O identificador do token anterior é inválido.");

        var agora = DateTime.UtcNow;

        if (dataExpiracao <= agora)
            throw new ArgumentException("A expiração do token deve ser futura.");

        return new TokenAtualizacao
        {
            SessaoId = sessaoId,
            HashToken = hashToken.ToArray(),
            TokenAnteriorId = tokenAnteriorId,
            DataCriacao = agora,
            DataExpiracao = dataExpiracao
        };
    }

    public void RegistrarUtilizacao(DateTime dataReferenciaUtc)
    {
        if (DataUtilizacao.HasValue || DataRevogacao.HasValue)
            throw new InvalidOperationException(
                "Este token já foi utilizado ou revogado.");

        if (dataReferenciaUtc >= DataExpiracao)
            throw new InvalidOperationException(
                "Este token está expirado.");

        DataUtilizacao = dataReferenciaUtc;
    }

    public void Revogar(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            throw new ArgumentException("O motivo da revogação é obrigatório.");

        if (motivo.Length > 40)
            throw new ArgumentException("O motivo excede o tamanho permitido.");

        if (DataRevogacao.HasValue)
            return;

        DataRevogacao = DateTime.UtcNow;
        MotivoRevogacao = motivo.Trim();
    }
}
