using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Seguranca;

public sealed class AlterarSenhaRequest
{
    [Required, StringLength(1024)]
    public string SenhaAtual { get; init; } = string.Empty;

    [Required, StringLength(1024)]
    public string NovaSenha { get; init; } = string.Empty;
}
