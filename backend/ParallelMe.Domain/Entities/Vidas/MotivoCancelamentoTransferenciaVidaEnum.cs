namespace ParallelMe.Domain.Entities.Vidas;

public enum MotivoCancelamentoTransferenciaVidaEnum : byte
{
    CancelamentoPeloProprietario = 1,
    DestinatarioRemovido = 2,
    SaidaVoluntariaDestinatario = 3,
    VidaInativada = 4,
    VidaEncaminhadaParaLixeira = 5
}
