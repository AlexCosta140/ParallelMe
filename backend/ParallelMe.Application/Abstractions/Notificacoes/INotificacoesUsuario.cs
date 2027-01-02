using ParallelMe.Application.DTOs.Notificacoes;

namespace ParallelMe.Application.Abstractions.Notificacoes;

public interface INotificacoesUsuario
{
    Task<IReadOnlyList<NotificacaoUsuario>> ListarAsync(Guid usuario, int pagina, bool somenteNaoLidas,
        bool arquivadas, CancellationToken ct, bool prioritarias = false, string? categoria = null,
        bool agruparPorCategoria = false);
    Task<IReadOnlyList<CategoriaCaixaNotificacoes>> CategoriasAsync(Guid usuario, bool somenteNaoLidas,
        bool arquivadas, bool prioritarias, CancellationToken ct);
    Task<NotificacaoUsuario?> ObterAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<int> MarcarTodasLidasAsync(Guid usuario, DateTime? ate, CancellationToken ct,
        string? categoria = null, bool prioritarias = false);
    Task<bool> MarcarNaoLidaAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<int> ContarNaoLidasAsync(Guid usuario, CancellationToken ct);
    Task<bool> MarcarLidaAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<bool> ArquivarAsync(Guid usuario, Guid id, bool arquivar, CancellationToken ct);
}
