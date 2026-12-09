namespace ParallelMe.Application.Abstractions.Seguranca;

public interface IPasswordHasher
{
    PasswordHashResult GerarHash(string senha);

    bool VerificarSenha(
        string senha,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash);

    // Implementações antigas não podem afirmar que uma senha é diferente
    // sem distinguir falhas de verificação.
    ResultadoVerificacaoHash VerificarSenhaDetalhada(
        string senha,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash) => ResultadoVerificacaoHash.DadosHashInvalidos;
}

public record PasswordHashResult(
    string PasswordHash,
    string AlgoritmoHash,
    string ParametrosHash);
