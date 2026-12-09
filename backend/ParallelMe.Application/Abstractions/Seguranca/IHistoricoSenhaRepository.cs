using ParallelMe.Application.DTOs.Seguranca;
namespace ParallelMe.Application.Abstractions.Seguranca;
public interface IHistoricoSenhaRepository
{
    Task<HistoricoSenhaDados?> ObterAsync(Guid usuarioId, int limite, CancellationToken ct = default);
    // Se houver transação EF externa, o chamador é responsável pelo commit/rollback.
    Task AplicarAsync(AlteracaoSenhaPreparada alteracao, CancellationToken ct = default);
}
