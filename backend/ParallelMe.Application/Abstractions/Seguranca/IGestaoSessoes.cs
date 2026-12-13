namespace ParallelMe.Application.Abstractions.Seguranca;

public sealed record SessaoResumo(Guid SessaoId, Guid? DispositivoId, string? UserAgent,
    DateTime DataCriacao, DateTime UltimaAtividade, DateTime DataExpiracao, bool Atual);

public interface IGestaoSessoes
{
    Task<IReadOnlyList<SessaoResumo>> ListarAsync(Guid usuario, Guid atual, int pagina, CancellationToken ct);
    Task<bool> EncerrarAsync(Guid usuario, Guid sessao, CancellationToken ct);
}
