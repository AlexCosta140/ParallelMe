namespace ParallelMe.Domain.Entities.Usuarios;

public class HistoricoSenha
{
    public long HistoricoSenhaId { get; private set; }

    public Guid UsuarioId { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public string AlgoritmoHash { get; private set; } = string.Empty;

    public string? ParametrosHash { get; private set; }

    public DateTime DataRegistro { get; private set; }

    private HistoricoSenha()
    {
    }

    public static HistoricoSenha Criar(
        Guid usuarioId,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("O identificador do usuário é obrigatório.");

        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("O hash da senha é obrigatório.");

        if (string.IsNullOrWhiteSpace(algoritmoHash))
            throw new ArgumentException("O algoritmo do hash é obrigatório.");

        if (passwordHash.Length > 1024)
            throw new ArgumentException("O hash da senha excede o tamanho permitido.");

        if (algoritmoHash.Length > 80)
            throw new ArgumentException("O nome do algoritmo excede o tamanho permitido.");

        if (parametrosHash?.Length > 1000)
            throw new ArgumentException("Os parâmetros do hash excedem o tamanho permitido.");

        return new HistoricoSenha
        {
            UsuarioId = usuarioId,
            PasswordHash = passwordHash,
            AlgoritmoHash = algoritmoHash,
            ParametrosHash = parametrosHash,
            DataRegistro = DateTime.UtcNow
        };
    }
}