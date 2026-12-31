using ParallelMe.Application.DTOs.Comercial;

namespace ParallelMe.Application.Abstractions.Comercial;

public interface ICancelamentoAssinatura
{
    Task<(ResultadoCancelamentoAssinatura Resultado, CancelamentoAssinaturaResponse? Assinatura)> AlterarAsync(
        Guid usuario, bool cancelar, CancellationToken ct);
}
