using ParallelMe.Application.DTOs.Comercial;

namespace ParallelMe.Application.Abstractions.Comercial;

public interface IConsultasComerciais
{
    Task<IReadOnlyList<PlanoCatalogo>> PlanosAsync(CancellationToken ct);
    Task<IReadOnlyList<PacoteCreditosCatalogo>> PacotesCreditosAsync(int pagina, CancellationToken ct);
    Task<IReadOnlyList<PacoteArmazenamentoCatalogo>> PacotesArmazenamentoAsync(int pagina, CancellationToken ct);
    Task<AssinaturaUsuario?> AssinaturaAsync(Guid usuario, CancellationToken ct);
    Task<SaldoCreditosUsuario> SaldoCreditosAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<ConsumoCreditosUsuario>> ConsumoAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<CotaArmazenamentoUsuario?> ArmazenamentoAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<PagamentoUsuario>> PagamentosAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<PagamentoUsuario?> PagamentoAsync(Guid usuario, Guid id, CancellationToken ct);
}
