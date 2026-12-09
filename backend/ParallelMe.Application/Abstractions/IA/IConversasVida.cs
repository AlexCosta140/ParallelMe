using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IConversasVida
{
    Task<IReadOnlyList<ConversaAcessivel>?> ListarAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct);
    Task<IReadOnlyList<MensagemConversa>?> MensagensAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, int pagina, CancellationToken ct);
    Task<(OperacaoConversa Resultado, Guid Id)> CriarAsync(Guid usuario, Guid vida, string? titulo, CancellationToken ct);
    Task<OperacaoConversa> EditarAsync(Guid usuario, Guid vida, Guid conversa, string? titulo, bool? arquivar, CancellationToken ct);
    Task<(OperacaoConversa Resultado, Guid Id)> CompartilharAsync(Guid usuario, Guid vida, Guid conversa,
        CompartilharConversaRequest dados, CancellationToken ct);
    Task<OperacaoConversa> RevogarAsync(Guid usuario, Guid vida, Guid conversa, Guid compartilhamento, CancellationToken ct);
    Task<IReadOnlyList<ResultadoPesquisaVida>?> PesquisarAsync(Guid usuario, Guid vida, string termo,
        Guid? categoria, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct);
}
