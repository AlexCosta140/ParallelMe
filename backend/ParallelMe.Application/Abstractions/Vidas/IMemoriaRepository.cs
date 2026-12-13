using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public interface IMemoriaRepository
{
    Task<IReadOnlyList<MemoriaResponse>?> ListarAsync(Guid usuario, Guid vida, MemoriasFiltro filtro,
        int pagina, CancellationToken ct);
    Task<MemoriaResponse?> ObterAsync(Guid usuario, Guid vida, Guid memoria, CancellationToken ct);
    Task<IReadOnlyList<MemoriaVersaoResponse>?> HistoricoAsync(Guid usuario, Guid vida, Guid memoria,
        int pagina, CancellationToken ct);
    Task<MemoriaVersaoResponse?> ObterVersaoAsync(Guid usuario, Guid vida, Guid memoria, int versao, CancellationToken ct);
    Task<(ResultadoGravacaoMemoria Resultado, Guid Id)> GravarAsync(Guid usuario, Guid vida,
        Guid? memoria, MemoriaRequest dados, CancellationToken ct);
    Task<IReadOnlyList<SugestaoMemoriaResponse>?> ListarSugestoesAsync(Guid usuario, Guid vida,
        int pagina, CancellationToken ct);
    Task<(ResultadoGravacaoMemoria Resultado, Guid Id)> DecidirSugestaoAsync(Guid usuario, Guid vida,
        Guid sugestao, DecisaoSugestaoMemoriaRequest dados, CancellationToken ct);
}
