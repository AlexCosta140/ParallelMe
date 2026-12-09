
namespace ParallelMe.Domain.Entities.Seguranca;

public class Sessao
{
    public Guid SessaoId { get; private set; }

    public Guid UsuarioId { get; private set; }

    public Guid? DispositivoId { get; private set; }

    public string StatusSessao { get; private set; } = string.Empty;

    public string? EnderecoIP { get; private set; }

    public string? UserAgent { get; private set; }

    public DateTime DataCriacao { get; private set; }

    public DateTime UltimaAtividade { get; private set; }

    public DateTime DataExpiracao { get; private set; }

    public DateTime? DataEncerramento { get; private set; }

    public string? MotivoEncerramento { get; private set; }

    public const string StatusAtiva = "ATIVA";
    public const string StatusEncerrada = "ENCERRADA";

    private Sessao()
    {
    }

    public static Sessao Criar(
        Guid usuarioId,
        Guid? dispositivoId,
        string? enderecoIP,
        string? userAgent,
        DateTime dataExpiracao)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("O identificador do usuário é obrigatório.");

        if (dispositivoId == Guid.Empty)
            throw new ArgumentException("O identificador do dispositivo é inválido.");

        if (enderecoIP?.Length > 45)
            throw new ArgumentException("O endereço IP excede o tamanho permitido.");

        if (userAgent?.Length > 1000)
            throw new ArgumentException("O User-Agent excede o tamanho permitido.");

        var agora = DateTime.UtcNow;

        if (dataExpiracao <= agora)
            throw new ArgumentException("A expiração da sessão deve ser futura.");

        return new Sessao
        {
            SessaoId = Guid.NewGuid(),
            UsuarioId = usuarioId,
            DispositivoId = dispositivoId,
            StatusSessao = StatusAtiva,
            EnderecoIP = enderecoIP,
            UserAgent = userAgent,
            DataCriacao = agora,
            UltimaAtividade = agora,
            DataExpiracao = dataExpiracao
        };
    }

    public void AtualizarAtividade(DateTime dataReferenciaUtc)
    {
        if (StatusSessao != StatusAtiva)
            throw new InvalidOperationException(
                "Não é possível atualizar uma sessão encerrada.");

        if (dataReferenciaUtc >= DataExpiracao)
            throw new InvalidOperationException(
                "Não é possível atualizar uma sessão expirada.");

        if (dataReferenciaUtc > UltimaAtividade)
            UltimaAtividade = dataReferenciaUtc;
    }

    public void Encerrar(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            throw new ArgumentException("O motivo do encerramento é obrigatório.");

        if (motivo.Length > 40)
            throw new ArgumentException("O motivo excede o tamanho permitido.");

        if (StatusSessao == StatusEncerrada)
            return;

        StatusSessao = StatusEncerrada;
        DataEncerramento = DateTime.UtcNow;
        MotivoEncerramento = motivo.Trim();
    }
}
