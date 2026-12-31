namespace ParallelMe.Application.Abstractions.Comercial;

public sealed record CicloArmazenamento(long CicloId, DateTime Inicio, DateTime Fim, string Status,
    long CotaPlanoBytes, long CotaAdicionalBytes, long UtilizadosBytes, long ReservadosBytes);

public sealed record MovimentoArmazenamento(long MovimentoId, string Tipo, long QuantidadeBytes, DateTime Data);

public sealed record ConsumoPorMidia(string Categoria, long ArquivosAtivos, decimal BytesAtivos,
    long ArquivosNaLixeira, decimal BytesNaLixeira);

public sealed record AlertaCotaArmazenamento(Guid NotificacaoId, int Percentual, DateTime Data, bool Lida, bool Arquivada);

public interface IExtratoArmazenamento
{
    Task<IReadOnlyList<CicloArmazenamento>> CiclosAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<CicloArmazenamento?> CicloAsync(Guid usuario, long id, CancellationToken ct);
    Task<IReadOnlyList<MovimentoArmazenamento>> MovimentosAsync(Guid usuario, DateTime? inicio, DateTime? fim,
        int pagina, CancellationToken ct);
    Task<MovimentoArmazenamento?> MovimentoAsync(Guid usuario, long id, CancellationToken ct);
    Task<IReadOnlyList<ConsumoPorMidia>> ConsumoPorMidiaAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<AlertaCotaArmazenamento>> AlertasAsync(Guid usuario, int pagina, CancellationToken ct);
}
