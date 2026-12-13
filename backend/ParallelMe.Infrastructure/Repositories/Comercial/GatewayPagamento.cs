namespace ParallelMe.Infrastructure.Repositories.Comercial;

public abstract class GatewayPagamento
{
    public abstract string Codigo { get; }
    public abstract string Ambiente { get; }
    internal abstract Task<string?> CriarPreferenciaAsync(Guid id, string nome, decimal valor, string moeda,
        DateTime expira, CancellationToken ct);
    internal abstract Task<PagamentoMercadoPago> ConsultarAsync(long id, CancellationToken ct);
    internal abstract Task<EstornoMercadoPago> EstornarAsync(long id, Guid operacao, decimal valor, CancellationToken ct);
    internal abstract Task<EstornoMercadoPago> ConsultarEstornoAsync(long id, long estorno, CancellationToken ct);
    internal abstract bool ValidarNotificacao(long pagamento, string requestId, string assinatura);
}
