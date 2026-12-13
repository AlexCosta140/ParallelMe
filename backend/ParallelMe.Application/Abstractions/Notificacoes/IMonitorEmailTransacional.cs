namespace ParallelMe.Application.Abstractions.Notificacoes;

public sealed record EntregaEmail(Guid EmailOutboxId, string Tipo, string Status, short Tentativas,
    DateTime DataCriacao, DateTime DataAgendada, DateTime? DataProximaTentativa,
    DateTime? DataEnvio, DateTime? DataFalha);

public sealed record TentativaEmail(short NumeroTentativa, string Resultado, DateTime DataInicio, DateTime? DataFim);
public sealed record TotalEntregaEmail(string Status, long Total);

public enum StatusMonitorEmail { Sucesso, Proibido, NaoEncontrado }
public sealed record ResultadoMonitorEmail<T>(StatusMonitorEmail Status, T? Dados = default);

public interface IMonitorEmailTransacional
{
    Task<ResultadoMonitorEmail<IReadOnlyList<EntregaEmail>>> ListarAsync(Guid operador, string? status, string? tipo,
        int pagina, CancellationToken ct);
    Task<ResultadoMonitorEmail<EntregaEmail>> ObterAsync(Guid operador, Guid id, CancellationToken ct);
    Task<ResultadoMonitorEmail<IReadOnlyList<TentativaEmail>>> TentativasAsync(Guid operador, Guid id,
        int pagina, CancellationToken ct);
    Task<ResultadoMonitorEmail<IReadOnlyList<TotalEntregaEmail>>> ResumoAsync(Guid operador, int horas, CancellationToken ct);
}
