namespace ParallelMe.Domain.Entities.Vidas;

public enum TipoEventoParticipanteVidaEnum : byte
{
    ConviteEnviado = 1,
    ConviteAceito = 2,
    ConviteRecusado = 3,
    ParticipanteRemovido = 4,
    SaidaVoluntaria = 5,
    PapelAlterado = 6,
    PropriedadeTransferida = 7,
    ConviteRevogado = 8,
    ParticipacaoReativada = 9,
    ProprietarioInicialCriado = 10,
    ConviteReenviado = 11,
    TransferenciaSolicitada = 12,
    TransferenciaRecusada = 13,
    TransferenciaCancelada = 14
}
