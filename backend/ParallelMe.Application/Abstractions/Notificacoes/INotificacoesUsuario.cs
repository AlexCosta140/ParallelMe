using ParallelMe.Application.DTOs.Notificacoes;

namespace ParallelMe.Application.Abstractions.Notificacoes;

public interface INotificacoesUsuario
{
    Task<IReadOnlyList<NotificacaoUsuario>> ListarAsync(Guid usuario, int pagina, bool somenteNaoLidas,
        bool arquivadas, CancellationToken ct, bool prioritarias = false);
    Task<NotificacaoUsuario?> ObterAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<int> MarcarTodasLidasAsync(Guid usuario, DateTime? ate, CancellationToken ct);
    Task<bool> MarcarNaoLidaAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<int> ContarNaoLidasAsync(Guid usuario, CancellationToken ct);
    Task<bool> MarcarLidaAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<bool> ArquivarAsync(Guid usuario, Guid id, bool arquivar, CancellationToken ct);
}
