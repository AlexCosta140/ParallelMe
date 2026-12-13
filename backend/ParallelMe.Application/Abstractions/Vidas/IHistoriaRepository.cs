using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public interface IHistoriaRepository
{
    Task<IReadOnlyList<HistoriaResponse>?> ListarAsync(Guid usuario, Guid vida, HistoriasFiltro filtro,
        int pagina, CancellationToken ct);
    Task<HistoriaResponse?> ObterAsync(Guid usuario, Guid vida, Guid historia, CancellationToken ct);
    Task<IReadOnlyList<HistoriaVersaoResponse>?> HistoricoAsync(Guid usuario, Guid vida, Guid historia,
        int pagina, CancellationToken ct);
    Task<HistoriaVersaoResponse?> ObterVersaoAsync(Guid usuario, Guid vida, Guid historia, int versao, CancellationToken ct);
    Task<(ResultadoGravacaoHistoria Resultado, Guid Id)> GravarAsync(Guid usuario, Guid vida,
        Guid? historia, HistoriaRequest dados, CancellationToken ct);
    Task<IReadOnlyList<AnexoHistoria>?> ListarAnexosAsync(Guid usuario, Guid vida, Guid historia, int pagina, CancellationToken ct);
    Task<ConteudoAnexoHistoria?> BaixarAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo, CancellationToken ct);
    Task<ResultadoAnexoHistoria> EnviarAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo,
        string nome, byte[] conteudo, CancellationToken ct);
    Task<IReadOnlyList<AnexoHistoriaLixeira>?> ListarAnexosLixeiraAsync(Guid usuario, Guid vida, Guid historia,
        int pagina, CancellationToken ct);
    Task<ResultadoAnexoHistoria> AlterarLixeiraAnexoAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo,
        int? diasRecuperacao, CancellationToken ct);
    Task<CapaHistoria?> ObterCapaAsync(Guid usuario, Guid vida, Guid historia, CancellationToken ct);
    Task<ResultadoAnexoHistoria> DefinirCapaAsync(Guid usuario, Guid vida, Guid historia, Guid? arquivo, CancellationToken ct);
}
