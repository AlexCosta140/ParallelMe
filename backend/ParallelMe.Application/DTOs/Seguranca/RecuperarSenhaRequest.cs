using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Seguranca;

public sealed class RecuperarSenhaRequest
{
    [Required, EmailAddress, StringLength(320)]
    public string Email { get; init; } = "";
}

public sealed class RedefinirSenhaRequest
{
    [Required, RegularExpression("^[A-Fa-f0-9]{64}$")]
    public string Token { get; init; } = "";

    [Required, StringLength(1024)]
    public string NovaSenha { get; init; } = "";
}
