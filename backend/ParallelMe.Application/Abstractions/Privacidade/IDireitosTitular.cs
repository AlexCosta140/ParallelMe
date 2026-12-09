using ParallelMe.Application.DTOs.Privacidade;

namespace ParallelMe.Application.Abstractions.Privacidade;

public interface IDireitosTitular
{
    Task<IReadOnlyList<SolicitacaoTitular>> ListarAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<SolicitacaoTitular?> ObterAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<Guid> AbrirAsync(Guid usuario, SolicitarDireitoRequest dados, CancellationToken ct);
    Task<ResultadoDireito> CancelarAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<IReadOnlyList<ConsentimentoTitular>> ConsentimentosAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<ResultadoDireito> RevogarAsync(Guid usuario, Guid id, CancellationToken ct);
}
