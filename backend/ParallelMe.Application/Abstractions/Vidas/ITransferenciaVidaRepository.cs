using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public interface ITransferenciaVidaRepository
{
    Task<IReadOnlyList<TransferenciaResumo>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct);
    Task<(ResultadoTransferencia Resultado, Guid Id)> SolicitarAsync(Guid usuario, Guid vida,
        SolicitarTransferenciaRequest dados, CancellationToken ct);
    Task<ResultadoTransferencia> ResponderAsync(Guid usuario, Guid vida, Guid transferencia, bool aceitar, CancellationToken ct);
    Task<ResultadoTransferencia> CancelarAsync(Guid usuario, Guid vida, Guid transferencia, CancellationToken ct);
}
