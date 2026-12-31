using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed class GatewayPagamentoFake(ParallelMeDbContext db) : GatewayPagamento
{
    public override string Codigo => "FAKE";
    public override string Ambiente => "TESTE";

    internal override Task<string?> CriarPreferenciaAsync(Guid id, string nome, decimal valor, string moeda,
        DateTime expira, CancellationToken ct) => Task.FromResult<string?>(null);

    internal override bool ValidarNotificacao(long pagamento, string requestId, string assinatura) => false;

    internal override Task<PagamentoMercadoPago> ConsultarAsync(long id, CancellationToken ct) =>
        throw new ParametroSistemaIndisponivelException("Use a confirmação autenticada de pagamentos simulados.");

    internal override async Task<EstornoMercadoPago> EstornarAsync(long id, Guid operacao, decimal valor, CancellationToken ct) =>
        new(await NovaReferenciaAsync(ct), "approved", valor);

    internal override Task<EstornoMercadoPago> ConsultarEstornoAsync(long id, long estorno, CancellationToken ct) =>
        throw new ParametroSistemaIndisponivelException("O simulador conclui o estorno imediatamente.");

    internal async Task<long> NovaReferenciaAsync(CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<long>("SELECT NEXT VALUE FOR pagamentos.ReferenciasSimuladas AS [Value]")
            .ToListAsync(ct)).Single();
}
