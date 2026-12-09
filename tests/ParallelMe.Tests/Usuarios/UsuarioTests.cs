using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Tests.Usuarios;

public sealed class UsuarioTests
{
    [Fact]
    public void Criar_DeveIniciarContaPendenteDeConfirmacao()
    {
        // Arrange
        var usuario = CriarUsuario();

        // Assert
        Assert.False(usuario.EmailConfirmado);
        Assert.Null(usuario.DataConfirmacaoEmail);
        Assert.Equal(
            StatusContaEnum.PendenteConfirmacao,
            usuario.StatusConta);
    }

    [Fact]
    public void ConfirmarEmail_DeveAtivarConta()
    {
        // Arrange
        var usuario = CriarUsuario();

        // Act
        usuario.ConfirmarEmail();

        // Assert
        Assert.True(usuario.EmailConfirmado);
        Assert.NotNull(usuario.DataConfirmacaoEmail);

        Assert.Equal(
            StatusContaEnum.Ativa,
            usuario.StatusConta);

        Assert.NotNull(usuario.DataAlteracao);

        Assert.InRange(
            usuario.DataConfirmacaoEmail.Value,
            DateTime.UtcNow.AddSeconds(-5),
            DateTime.UtcNow);
    }

    [Fact]
    public void ConfirmarEmail_QuandoJaConfirmado_DeveLancarExcecao()
    {
        // Arrange
        var usuario = CriarUsuario();
        usuario.ConfirmarEmail();

        // Act
        var excecao = Assert.Throws<InvalidOperationException>(
            () => usuario.ConfirmarEmail());

        // Assert
        Assert.Equal(
            "O e-mail já foi confirmado.",
            excecao.Message);
    }

    private static Usuario CriarUsuario()
    {
        var agora = DateTime.UtcNow;

        return Usuario.Criar(
            "Usuario",
            "Teste",
            "usuario@parallelme.com",
            "USUARIO@PARALLELME.COM",
            new DateOnly(1990, 1, 1),
            "1.0",
            agora,
            "1.0",
            agora,
            "hash-ficticio",
            "PBKDF2-HMAC-SHA256",
            "{}");
    }
}