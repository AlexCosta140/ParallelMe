using ParallelMe.Application.DTOs.Seguranca;
namespace ParallelMe.Application.Abstractions.Seguranca;
// Componente interno: não autentica nem autoriza o usuário.
public interface IHistoricoSenhaService
{
    Task<AlteracaoSenhaPreparada> PrepararAsync(Guid usuarioId, string novaSenha, CancellationToken ct = default);
    Task AplicarAsync(AlteracaoSenhaPreparada alteracao, CancellationToken ct = default);
}
