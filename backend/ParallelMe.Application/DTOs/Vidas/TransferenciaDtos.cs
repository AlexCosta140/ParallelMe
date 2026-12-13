using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Vidas;

public sealed class SolicitarTransferenciaRequest
{
    public Guid DestinatarioId { get; init; }

    [Range(1, 3)]
    public byte DestinoProprietarioAtual { get; init; }
}

public sealed class ResponderTransferenciaRequest
{
    [Required]
    public bool? Aceitar { get; init; }
}

public sealed record TransferenciaResumo(Guid TransferenciaId, Guid ProprietarioAtualUsuarioId,
    Guid DestinatarioUsuarioId, byte DestinoProprietarioAtual, byte Status, DateTime ExpiraEm);

public enum ResultadoTransferencia { Sucesso, NaoEncontrada, Conflito, SemCapacidade, CapacidadeIndisponivel }
