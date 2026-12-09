using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Vidas;

public sealed class CriarConviteRequest
{
    [Required, EmailAddress, StringLength(320)]
    public string Email { get; init; } = "";

    [Range(2, 3)]
    public byte Papel { get; init; }
}

public sealed class ResponderConviteRequest
{
    [Required, RegularExpression("^[A-Fa-f0-9]{64}$")]
    public string Token { get; init; } = "";

    [Required]
    public bool? Aceitar { get; init; }
}

public sealed record ConviteResumo(Guid ConviteId, string Email, byte Papel, byte Status, DateTime ExpiraEm);
public enum StatusOperacaoConvite { Sucesso, NaoEncontrado, Conflito, Limite, Aguarde }
