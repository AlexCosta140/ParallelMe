using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record CotacaoUpgradeWeb(Guid AssinaturaId, Guid CicloId, Guid PlanoDestinoId, string Nome,
    decimal ValorPagoNoCiclo, decimal ValorMensalDestino, decimal ValorProporcional, string Moeda,
    DateTimeOffset CalculadaEm, DateTimeOffset FimDoCiclo);

public sealed class CotacoesUpgradeWeb(ParallelMeDbContext db, TimeProvider relogio)
{
    private sealed record Oferta(Guid AssinaturaId, Guid CicloId, Guid PlanoDestinoId, string Nome,
        decimal ValorPagoNoCiclo, decimal ValorMensalDestino, string Moeda, DateTime Inicio, DateTime Fim);

    public async Task<List<CotacaoUpgradeWeb>?> ListarAsync(Guid usuario, Guid assinatura, CancellationToken ct)
    {
        var acesso = new SegurancaVida(db).Elegiveis(usuario);
        if (!await db.Assinaturas.AnyAsync(a => a.UsuarioId == usuario && a.AssinaturaId == assinatura && acesso.Any(), ct))
            return null;

        var agora = relogio.GetUtcNow();
        var ofertas = await Ofertas(usuario, assinatura, agora.UtcDateTime).OrderBy(o => o.ValorMensalDestino)
            .ThenBy(o => o.PlanoDestinoId).ToListAsync(ct);
        return ofertas.Select(o => Calcular(o, agora)).ToList();
    }

    public Task<CotacaoUpgradeWeb?> ObterAsync(Guid usuario, Guid assinatura, Guid destino, CancellationToken ct)
        => ObterNoInstanteAsync(usuario, assinatura, destino, relogio.GetUtcNow(), null, ct);

    internal async Task<CotacaoUpgradeWeb?> ObterNoInstanteAsync(Guid usuario, Guid assinatura, Guid destino,
        DateTimeOffset agora, Guid? ignorarTransacao, CancellationToken ct)
    {
        var oferta = await Ofertas(usuario, assinatura, agora.UtcDateTime, ignorarTransacao)
            .SingleOrDefaultAsync(o => o.PlanoDestinoId == destino, ct);
        return oferta is null ? null : Calcular(oferta, agora);
    }

    private IQueryable<Oferta> Ofertas(Guid usuario, Guid assinatura, DateTime agora, Guid? ignorarTransacao = null)
        => db.Database.SqlQuery<Oferta>($"""
            SELECT a.AssinaturaId, f.CicloAssinaturaId AS CicloId, destino.PlanoId AS PlanoDestinoId, destino.Nome,
                f.ValorCobrado AS ValorPagoNoCiclo, destino.ValorMensal AS ValorMensalDestino, destino.Moeda,
                f.DataInicio AS Inicio, f.DataFim AS Fim
            FROM assinaturas.Assinaturas a
            JOIN assinaturas.Planos atual ON atual.PlanoId = a.PlanoId
            JOIN assinaturas.Planos destino ON destino.CodigoPlano > atual.CodigoPlano AND destino.Ativo = 1
                AND destino.DisponivelParaVenda = 1 AND destino.Moeda = atual.Moeda
                AND destino.ValorMensal > atual.ValorMensal AND destino.QuantidadeVidasIncluidas >= atual.QuantidadeVidasIncluidas
            CROSS APPLY (
                SELECT TOP (1) c.CicloAssinaturaId, c.DataInicio, c.DataFim, c.ValorCobrado, c.PlanoId, c.Moeda
                FROM assinaturas.CiclosAssinatura c
                WHERE c.AssinaturaId = a.AssinaturaId AND c.StatusCiclo = 'PAGO'
                    AND c.DataInicio <= {agora} AND c.DataFim > {agora}
                ORDER BY c.NumeroCiclo DESC, c.CicloAssinaturaId
            ) f
            WHERE a.UsuarioId = {usuario} AND a.AssinaturaId = {assinatura} AND a.StatusAssinatura = 'ATIVA'
                AND a.CancelamentoAgendado = 0 AND a.RenovacaoAutomatica = 0
                AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL','FAKE')
                AND f.PlanoId = a.PlanoId AND f.DataFim = a.DataFimPeriodoAtual
                AND f.Moeda = 'BRL' AND destino.Moeda = f.Moeda AND destino.ValorMensal > f.ValorCobrado
                AND EXISTS (SELECT 1 FROM armazenamento.CotasPlano c WHERE c.CodigoPlano = destino.CodigoPlano AND c.Ativa = 1)
                AND NOT EXISTS (SELECT 1 FROM assinaturas.UpgradesWeb u JOIN pagamentos.Transacoes p ON p.TransacaoId = u.TransacaoId
                    WHERE p.CicloAssinaturaId = f.CicloAssinaturaId AND u.Estado = 'APLICADO')
                AND NOT EXISTS (SELECT 1 FROM assinaturas.AlteracoesAgendadas m
                    WHERE m.AssinaturaId = a.AssinaturaId AND m.StatusAlteracao = 'AGENDADA')
                AND NOT EXISTS (SELECT 1 FROM pagamentos.Reembolsos r
                    JOIN pagamentos.Transacoes origem ON origem.TransacaoId = r.TransacaoId
                    WHERE origem.AssinaturaId = a.AssinaturaId AND r.StatusReembolso IN ('SOLICITADO','PROCESSANDO'))
                AND NOT EXISTS (SELECT 1 FROM pagamentos.Transacoes t WHERE t.UsuarioId = {usuario}
                    AND t.TipoOrigem = 'ASSINATURA' AND t.StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO')
                    AND ({ignorarTransacao} IS NULL OR t.TransacaoId <> {ignorarTransacao})
                    AND t.DataExpiracao > {agora})
            """).Where(_ => new SegurancaVida(db).Elegiveis(usuario).Any());

    private static CotacaoUpgradeWeb Calcular(Oferta oferta, DateTimeOffset agora)
    {
        var duracao = oferta.Fim - oferta.Inicio;
        var restante = oferta.Fim - agora.UtcDateTime;
        var diferenca = oferta.ValorMensalDestino - oferta.ValorPagoNoCiclo;
        var proporcional = decimal.Round(diferenca * restante.Ticks / duracao.Ticks, 2, MidpointRounding.AwayFromZero);
        return new(oferta.AssinaturaId, oferta.CicloId, oferta.PlanoDestinoId, oferta.Nome, oferta.ValorPagoNoCiclo,
            oferta.ValorMensalDestino, Math.Max(0.01m, proporcional), oferta.Moeda, agora, new(oferta.Fim, TimeSpan.Zero));
    }
}
