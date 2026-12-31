using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed partial class FluxoPagamentos
{
    public async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> ComprarVagasAsync(
        Guid usuario, int vagas, decimal valorEsperado, Guid idempotencia, CancellationToken ct)
    {
        var (resultado, pedido) = await PrepararCompraVagasAsync(usuario, vagas, valorEsperado, idempotencia, ct);
        return pedido is null ? (resultado, null) : await PublicarCheckoutAsync(usuario, pedido, ct);
    }

    private async Task<(ResultadoFinanceiro Resultado, Pedido? Pedido)> PrepararCompraVagasAsync(
        Guid usuario, int vagas, decimal valorEsperado, Guid idempotencia, CancellationToken ct)
    {
        var chave = $"{usuario:N}:{idempotencia:N}";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return (ResultadoFinanceiro.NaoEncontrado, null);

        var anterior = await db.Database.SqlQuery<Guid>($"""
            SELECT TransacaoId AS [Value] FROM pagamentos.Transacoes WHERE UsuarioId = {usuario} AND ChaveIdempotencia = {chave}
            """).SingleOrDefaultAsync(ct);
        if (anterior != Guid.Empty)
        {
            var quantidade = await db.Database.SqlQuery<int>($"""
                SELECT CONVERT(int, Vagas) AS [Value] FROM assinaturas.ComprasVagasWeb WHERE TransacaoId = {anterior}
                """).SingleOrDefaultAsync(ct);
            var existente = await Pedidos().SingleAsync(p => p.TransacaoId == anterior, ct);
            return quantidade == vagas && existente.Valor == valorEsperado
                ? (ResultadoFinanceiro.Sucesso, existente) : (ResultadoFinanceiro.Conflito, null);
        }

        var agora = DateTime.UtcNow;
        var oferta = await ComprasVagasWeb.ObterOfertaAsync(db, usuario, agora, ct);
        if (oferta is null)
            return (ResultadoFinanceiro.NaoEncontrado, null);
        var cotacao = oferta.Cotar(vagas, agora);
        if (cotacao.Valor != valorEsperado)
            return (ResultadoFinanceiro.Conflito, null);
        var provedor = await Provedores(mercadoPago.Ambiente, true).Select(id => (Guid?)id).SingleOrDefaultAsync(ct)
            ?? throw new ParametroSistemaIndisponivelException("Checkout indisponível para novas transações.");
        var id = Guid.NewGuid();
        var expira = agora.AddMinutes(30) < oferta.Fim ? agora.AddMinutes(30) : oferta.Fim;
        var descricao = vagas == 1 ? "Uma vaga de vida adicional" : $"{vagas} vagas de vida adicional";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, ProvedorPagamentoId, AssinaturaId, TipoOrigem,
                ChaveIdempotencia, Valor, Moeda, Descricao, DataCriacao, DataExpiracao)
            VALUES ({id}, {usuario}, {provedor}, {oferta.AssinaturaId}, 'VIDA_ADICIONAL',
                {chave}, {cotacao.Valor}, {cotacao.Moeda}, {descricao}, {agora}, {expira});
            INSERT assinaturas.ComprasVagasWeb (TransacaoId, CicloAssinaturaId, Vagas, ValidaAte)
            VALUES ({id}, {oferta.CicloId}, {vagas}, {oferta.Fim});
            INSERT pagamentos.HistoricoTransacoes (TransacaoId, StatusNovo, Evento, DataEvento)
            VALUES ({id}, 'CRIADA', 'COMPRA_VAGAS_WEB', {agora});
            """, ct);
        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, pedido);
    }
}
