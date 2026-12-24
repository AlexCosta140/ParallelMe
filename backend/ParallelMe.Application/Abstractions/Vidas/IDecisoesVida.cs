using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public interface IDecisoesVida
{
    Task<IReadOnlyList<BifurcacaoResponse>?> ListarBifurcacoesAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct);
    Task<BifurcacaoResponse?> ObterBifurcacaoAsync(Guid usuario, Guid vida, Guid bifurcacao, CancellationToken ct);
    Task<(ResultadoDecisao Resultado, Guid Id)> CriarBifurcacaoAsync(Guid usuario, Guid vida,
        BifurcacaoRequest dados, CancellationToken ct);
    Task<IReadOnlyList<AlternativaResponse>?> ListarAlternativasAsync(Guid usuario, Guid vida,
        Guid bifurcacao, int pagina, CancellationToken ct);
    Task<AlternativaResponse?> ObterAlternativaAsync(Guid usuario, Guid vida, Guid bifurcacao,
        Guid alternativa, CancellationToken ct);
    Task<(ResultadoDecisao Resultado, Guid Id)> AdicionarAlternativaAsync(Guid usuario, Guid vida, Guid bifurcacao,
        AlternativaRequest dados, CancellationToken ct);
    Task<IReadOnlyList<MissaoResponse>> ListarMissoesAsync(Guid usuario, byte? status, int pagina,
        CancellationToken ct, string? filtroPrazo = null, DateTime? conclusaoDe = null, DateTime? conclusaoAntesDe = null);
    Task<MissaoResponse?> ObterMissaoAsync(Guid usuario, Guid missao, CancellationToken ct);
    Task<(ResultadoDecisao Resultado, Guid Id)> CriarMissaoAsync(Guid usuario, MissaoRequest dados, CancellationToken ct);
    Task<ResultadoDecisao> AlterarStatusMissaoAsync(Guid usuario, Guid missao,
        AlterarStatusMissaoRequest dados, CancellationToken ct);
}
