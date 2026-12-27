using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IConversasVida
{
    Task<IReadOnlyList<ConversaAcessivel>?> ListarAsync(Guid usuario, Guid vida, int pagina,
        CancellationToken ct, bool somenteFavoritas = false, Guid? pasta = null, bool? arquivadas = null);
    Task<IReadOnlyList<PastaConversa>?> ListarPastasAsync(Guid usuario, Guid vida, int pagina, CancellationToken ct);
    Task<(OperacaoConversa Resultado, Guid Id)> GravarPastaAsync(Guid usuario, Guid vida, Guid? pasta,
        string nome, CancellationToken ct);
    Task<OperacaoConversa> ExcluirPastaAsync(Guid usuario, Guid vida, Guid pasta, CancellationToken ct);
    Task<OperacaoConversa> MoverParaPastaAsync(Guid usuario, Guid vida, Guid conversa, Guid? compartilhamento,
        Guid? pasta, CancellationToken ct);
    Task<OperacaoConversa> AlterarFavoritoAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, bool favoritar, CancellationToken ct);
    Task<ResumoConversa?> ResumirAsync(Guid usuario, Guid vida, Guid conversa, Guid? compartilhamento, CancellationToken ct);
    Task<IReadOnlyList<AnexoConversaItem>?> ListarAnexosAsync(Guid usuario, Guid vida, Guid conversa,
        string? formato, string? nome, int pagina, CancellationToken ct);
    Task<AnexoConversaDownload?> BaixarAnexoAsync(Guid usuario, Guid vida, Guid conversa, Guid mensagem, CancellationToken ct);
    Task<IReadOnlyList<MensagemConversa>?> MensagensAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, int pagina, CancellationToken ct, bool maisRecentes = false, long? antesDe = null);
    Task<(OperacaoConversa Resultado, Guid Id)> CriarAsync(Guid usuario, Guid vida, string? titulo, CancellationToken ct);
    Task<OperacaoConversa> ClassificarAsync(Guid usuario, Guid vida, Guid conversa, Guid? categoria, CancellationToken ct);
    Task<OperacaoConversa> EditarAsync(Guid usuario, Guid vida, Guid conversa, string? titulo, bool? arquivar, CancellationToken ct);
    Task<(OperacaoConversa Resultado, Guid Id)> CompartilharAsync(Guid usuario, Guid vida, Guid conversa,
        CompartilharConversaRequest dados, CancellationToken ct);
    Task<OperacaoConversa> RevogarAsync(Guid usuario, Guid vida, Guid conversa, Guid compartilhamento, CancellationToken ct);
    Task<ResumoPesquisaVida?> ResumirPesquisaAsync(Guid usuario, Guid vida, string termo, Guid? categoria,
        DateOnly? de, DateOnly? ate, CancellationToken ct, byte? visibilidade = null);
    Task<IReadOnlyList<ResultadoPesquisaVida>?> PesquisarAsync(Guid usuario, Guid vida, string termo,
        Guid? categoria, DateOnly? de, DateOnly? ate, int pagina, CancellationToken ct, string? tipo = null,
        byte? visibilidade = null);
    Task<PontoConversaPesquisa?> LocalizarNaConversaAsync(Guid usuario, Guid vida, Guid conversa,
        Guid? compartilhamento, string termo, CancellationToken ct);
    Task<IReadOnlyList<MemoriaUtilizadaResposta>?> MemoriasUtilizadasAsync(Guid usuario, Guid vida,
        Guid conversa, Guid mensagem, Guid? compartilhamento, int pagina, CancellationToken ct);
    Task<IReadOnlyList<MemoriaDisponivelConversa>?> MemoriasDisponiveisAsync(Guid usuario, Guid vida,
        Guid conversa, int pagina, CancellationToken ct);
    Task<IReadOnlyList<MemoriaBloqueadaConversa>?> MemoriasBloqueadasAsync(Guid usuario, Guid vida,
        Guid conversa, int pagina, CancellationToken ct);
    Task<OperacaoConversa> AlterarBloqueioMemoriaAsync(Guid usuario, Guid vida, Guid conversa,
        Guid memoria, bool bloquear, CancellationToken ct);
}
