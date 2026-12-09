using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public interface IConviteVidaRepository
{
    Task<IReadOnlyList<ConviteResumo>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct);
    Task<(StatusOperacaoConvite Status, Guid Id)> CriarAsync(Guid usuario, Guid vida, CriarConviteRequest dados, CancellationToken ct);
    Task<StatusOperacaoConvite> RevogarAsync(Guid usuario, Guid vida, Guid convite, CancellationToken ct);
    Task<StatusOperacaoConvite> ResponderAsync(Guid usuario, string token, bool aceitar, CancellationToken ct);
}
