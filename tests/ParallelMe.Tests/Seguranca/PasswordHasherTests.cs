using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Seguranca;

public class PasswordHasherTests
{
    private readonly PasswordHasher _hasher = new();

    [Fact]
    public void GerarHash_DeveGerarHashValido()
    {
        // Arrange
        const string senha = "MinhaSenhaSegura@2026";

        // Act
        var resultado = _hasher.GerarHash(senha);

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(resultado.PasswordHash));
        Assert.Equal("PBKDF2-HMAC-SHA256", resultado.AlgoritmoHash);
        Assert.False(string.IsNullOrWhiteSpace(resultado.ParametrosHash));
        Assert.NotEqual(senha, resultado.PasswordHash);
    }

    [Fact]
    public void VerificarSenha_DeveAceitarSenhaCorreta()
    {
        // Arrange
        const string senha = "MinhaSenhaSegura@2026";

        var resultado = _hasher.GerarHash(senha);

        // Act
        var valido = _hasher.VerificarSenha(
            senha,
            resultado.PasswordHash,
            resultado.AlgoritmoHash,
            resultado.ParametrosHash);

        // Assert
        Assert.True(valido);
    }

    [Fact]
    public void VerificarSenha_DeveRejeitarSenhaIncorreta()
    {
        // Arrange
        var resultado = _hasher.GerarHash("MinhaSenhaSegura@2026");

        // Act
        var valido = _hasher.VerificarSenha(
            "SenhaErrada@2026",
            resultado.PasswordHash,
            resultado.AlgoritmoHash,
            resultado.ParametrosHash);

        // Assert
        Assert.False(valido);
    }

    [Fact]
    public void GerarHash_DeveProduzirHashesDiferentesParaMesmaSenha()
    {
        // Arrange
        const string senha = "MinhaSenhaSegura@2026";

        // Act
        var primeiro = _hasher.GerarHash(senha);
        var segundo = _hasher.GerarHash(senha);

        // Assert
        Assert.NotEqual(primeiro.PasswordHash, segundo.PasswordHash);
        Assert.NotEqual(primeiro.ParametrosHash, segundo.ParametrosHash);
    }
}