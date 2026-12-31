namespace ParallelMe.Application.DTOs.Comercial;

public sealed record CancelamentoAssinaturaResponse(Guid AssinaturaId, bool CancelamentoAgendado,
    DateTime DataFimPeriodoPago, DateTime? DataCancelamentoEfetivo);

public enum ResultadoCancelamentoAssinatura { Sucesso, NaoEncontrada, Conflito }
