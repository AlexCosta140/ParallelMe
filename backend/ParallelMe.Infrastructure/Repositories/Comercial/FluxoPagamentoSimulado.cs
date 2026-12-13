using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed partial class FluxoPagamentos
{
    public async Task<ResultadoFinanceiro> SimularAsync(Guid usuario, Guid transacao, bool aprovar, CancellationToken ct)
    {
        if (mercadoPago is not GatewayPagamentoFake fake)
            return ResultadoFinanceiro.NaoEncontrado;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return ResultadoFinanceiro.NaoEncontrado;
        var provedor = await Provedores(fake.Ambiente, false).Select(id => (Guid?)id).SingleOrDefaultAsync(ct);
        var pedido = await Pedidos().SingleOrDefaultAsync(p => p.TransacaoId == transacao && p.UsuarioId == usuario &&
            p.ProvedorPagamentoId == provedor && p.Valor > 0, ct);
        if (pedido is null || provedor is null)
            return ResultadoFinanceiro.NaoEncontrado;

        var destino = aprovar ? "PAGA" : "RECUSADA";
        if (pedido.StatusTransacao == destino)
            return ResultadoFinanceiro.Sucesso;

        var agora = DateTime.UtcNow;
        if (pedido.StatusTransacao != "AGUARDANDO_PAGAMENTO" || pedido.DataExpiracao is null || pedido.DataExpiracao <= agora)
            return ResultadoFinanceiro.Conflito;

        if (aprovar)
        {
            var referencia = (await fake.NovaReferenciaAsync(ct)).ToString(CultureInfo.InvariantCulture);
            await AplicarPagamentoAsync(pedido, referencia, agora, ct);
        }
        else
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE pagamentos.Transacoes SET StatusTransacao = 'RECUSADA', DataAlteracao = {agora}, UrlCheckout = NULL
                WHERE TransacaoId = {transacao};
                INSERT pagamentos.HistoricoTransacoes (TransacaoId, StatusAnterior, StatusNovo, Evento, DataEvento)
                VALUES ({transacao}, 'AGUARDANDO_PAGAMENTO', 'RECUSADA', 'RECUSA_SIMULADA', {agora});
                """, ct);
        }

        await tx.CommitAsync(ct);
        return ResultadoFinanceiro.Sucesso;
    }
}
