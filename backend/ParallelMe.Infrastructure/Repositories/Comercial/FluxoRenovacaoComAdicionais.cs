using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record ConfirmacaoAdicionaisRenovacao(byte[] Versao, decimal ValorEsperado);
public sealed record AdicionaisRenovacaoPagos(Guid TransacaoId, Guid? CicloAssinaturaId, string Status, int Vagas,
    int? PacoteEspacoId, long EspacoBytes, decimal ValorPlano, decimal ValorVagas, decimal ValorEspaco, string Moeda);

public sealed partial class FluxoPagamentos
{
    public async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> RenovarComAdicionaisAsync(Guid usuario,
        Guid assinatura, Guid idempotencia, ConfirmacaoAdicionaisRenovacao confirmacao, CancellationToken ct)
    {
        var plano = await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinatura && a.UsuarioId == usuario)
            .Select(a => (Guid?)a.PlanoId).SingleOrDefaultAsync(ct);
        if (plano is null)
            return (ResultadoFinanceiro.NaoEncontrado, null);
        var (resultado, pedido) = await PrepararCheckoutAsync(usuario,
            new() { Tipo = "ASSINATURA", ProdutoId = plano.Value, Idempotencia = idempotencia },
            assinatura, null, ct, confirmacao);
        return pedido is null ? (resultado, null) : await PublicarCheckoutAsync(usuario, pedido, ct);
    }

    public Task<AdicionaisRenovacaoPagos?> ConsultarAdicionaisPagosAsync(Guid usuario, Guid assinatura, Guid transacao,
        CancellationToken ct) => db.Database.SqlQuery<AdicionaisRenovacaoPagos>($"""
        SELECT t.TransacaoId, t.CicloAssinaturaId, t.StatusTransacao AS Status, r.Vagas, r.PacoteEspacoId,
            r.EspacoBytes, r.ValorPlano, r.ValorVagas, r.ValorEspaco, t.Moeda
        FROM assinaturas.AdicionaisPagosRenovacao r JOIN pagamentos.Transacoes t ON t.TransacaoId = r.TransacaoId
        WHERE t.TransacaoId = {transacao} AND t.UsuarioId = {usuario} AND t.AssinaturaId = {assinatura}
        """).SingleOrDefaultAsync(ct);

    private async Task<bool> MesmaSelecaoAdicionaisAsync(Pedido pedido, ConfirmacaoAdicionaisRenovacao? confirmacao,
        CancellationToken ct)
    {
        var versao = await db.Database.SqlQuery<byte[]>($"""
            SELECT VersaoSelecao AS [Value] FROM assinaturas.AdicionaisPagosRenovacao WHERE TransacaoId = {pedido.TransacaoId}
            """).SingleOrDefaultAsync(ct);
        return confirmacao is null ? versao is null :
            versao is not null && versao.AsSpan().SequenceEqual(confirmacao.Versao) && pedido.Valor == confirmacao.ValorEsperado;
    }
}
