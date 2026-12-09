namespace ParallelMe.Domain.Entities.Usuarios;

public class Credencial
{
    public Guid UsuarioId { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public string AlgoritmoHash { get; private set; } = string.Empty;

    public string? ParametrosHash { get; private set; }

    public DateTime DataCriacao { get; private set; }

    public DateTime? DataAlteracao { get; private set; }

    public DateTime DataUltimaAlteracaoSenha { get; private set; }

    public bool ExigirTrocaSenha { get; private set; }

    private Credencial()
    {
    }

    public static Credencial Criar(
        Guid usuarioId,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("O identificador do usuário é obrigatório.");

        ValidarDadosHash(passwordHash, algoritmoHash, parametrosHash);

        var agora = DateTime.UtcNow;

        return new Credencial
        {
            UsuarioId = usuarioId,
            PasswordHash = passwordHash,
            AlgoritmoHash = algoritmoHash,
            ParametrosHash = parametrosHash,
            DataCriacao = agora,
            DataUltimaAlteracaoSenha = agora,
            ExigirTrocaSenha = false
        };
    }

    public void AlterarSenha(
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash)
    {
        ValidarDadosHash(passwordHash, algoritmoHash, parametrosHash);

        var agora = DateTime.UtcNow;

        PasswordHash = passwordHash;
        AlgoritmoHash = algoritmoHash;
        ParametrosHash = parametrosHash;

        DataAlteracao = agora;
        DataUltimaAlteracaoSenha = agora;
        ExigirTrocaSenha = false;
    }

    private static void ValidarDadosHash(
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash)
    {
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
    }
}