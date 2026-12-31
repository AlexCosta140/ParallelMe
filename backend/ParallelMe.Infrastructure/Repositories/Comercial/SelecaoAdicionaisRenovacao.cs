using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record SelecaoRenovacao(int Vagas, int? PacoteEspacoId, DateTime? AlteradaEm, byte[]? Versao);
public sealed record CotacaoRenovacaoAdicionais(Guid AssinaturaId, Guid PlanoId, decimal ValorPlano,
    int Vagas, decimal ValorVagas, int? PacoteEspacoId, decimal ValorEspaco, long EspacoBytes, DateTime? FimPeriodoAtual)
{
    public string Moeda => "BRL";
    public decimal Total => ValorPlano + ValorVagas + ValorEspaco;
}

public sealed class SelecaoAdicionaisRenovacao(ParallelMeDbContext db)
{
    private sealed record AssinaturaWeb(Guid AssinaturaId, Guid PlanoId, DateTime? FimPeriodoAtual, bool Disponivel);
    private static readonly SelecaoRenovacao Vazia = new(0, null, null, null);

    public async Task<SelecaoRenovacao?> ObterAsync(Guid usuario, Guid assinatura, CancellationToken ct)
    {
        if (!await Assinaturas(usuario).AnyAsync(a => a.AssinaturaId == assinatura, ct))
            return null;
        return await SelecaoAsync(assinatura, ct) ?? Vazia;
    }

    public async Task<ResultadoRenovacao<CotacaoRenovacaoAdicionais>> CotarAsync(Guid usuario, Guid assinatura, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var atual = await Assinaturas(usuario).SingleOrDefaultAsync(a => a.AssinaturaId == assinatura, ct);
        if (atual is null)
            return new(ResultadoFinanceiro.NaoEncontrado);
        var selecao = await SelecaoAsync(assinatura, ct) ?? Vazia;
        var cotacao = atual.Disponivel ? await CotarAsync(atual, selecao.Vagas, selecao.PacoteEspacoId, ct) : null;
        await tx.CommitAsync(ct);
        return cotacao is null ? new(ResultadoFinanceiro.Conflito) : new(ResultadoFinanceiro.Sucesso, cotacao);
    }

    internal async Task<CotacaoRenovacaoAdicionais?> ParaCheckoutAsync(Guid usuario, Guid assinatura,
        ConfirmacaoAdicionaisRenovacao confirmacao, CancellationToken ct)
    {
        var atual = await Assinaturas(usuario).SingleOrDefaultAsync(a => a.AssinaturaId == assinatura, ct);
        if (atual is not { Disponivel: true })
            return null;
        var selecao = await SelecaoAsync(assinatura, ct);
        if (selecao?.Versao is null || !selecao.Versao.AsSpan().SequenceEqual(confirmacao.Versao) ||
            (selecao.Vagas == 0 && selecao.PacoteEspacoId is null))
            return null;
        var cotacao = await CotarAsync(atual, selecao.Vagas, selecao.PacoteEspacoId, ct);
        return cotacao?.Total == confirmacao.ValorEsperado ? cotacao : null;
    }

    public async Task<ResultadoRenovacao<SelecaoRenovacao>> SalvarAsync(Guid usuario, Guid assinatura, int vagas,
        int? pacote, byte[]? versao, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return new(ResultadoFinanceiro.NaoEncontrado);

        var atual = await Assinaturas(usuario).SingleOrDefaultAsync(a => a.AssinaturaId == assinatura, ct);
        if (atual is null)
            return new(ResultadoFinanceiro.NaoEncontrado);

        var anterior = await SelecaoAsync(assinatura, ct);
        if ((anterior?.Versao is null) != (versao is null) ||
            (anterior?.Versao is { } bytes && !bytes.AsSpan().SequenceEqual(versao)))
            return new(ResultadoFinanceiro.Conflito);

        if ((vagas > 0 || pacote.HasValue) && (!atual.Disponivel || await CotarAsync(atual, vagas, pacote, ct) is null))
            return new(ResultadoFinanceiro.Conflito);

        if (anterior is null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT assinaturas.SelecaoAdicionaisRenovacao (AssinaturaId, Vagas, PacoteEspacoId)
                VALUES ({assinatura}, {vagas}, {pacote});
                """, ct);
        else if (anterior.Vagas != vagas || anterior.PacoteEspacoId != pacote)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.SelecaoAdicionaisRenovacao SET Vagas = {vagas}, PacoteEspacoId = {pacote},
                    AlteradaEm = SYSUTCDATETIME()
                WHERE AssinaturaId = {assinatura};
                """, ct);

        var gravada = await SelecaoAsync(assinatura, ct);
        await tx.CommitAsync(ct);
        return new(ResultadoFinanceiro.Sucesso, gravada);
    }

    private IQueryable<AssinaturaWeb> Assinaturas(Guid usuario)
    {
        var elegiveis = new SegurancaVida(db).Elegiveis(usuario);
        return db.Database.SqlQuery<AssinaturaWeb>($"""
            SELECT a.AssinaturaId, a.PlanoId, a.DataFimPeriodoAtual AS FimPeriodoAtual,
                CONVERT(bit, CASE WHEN a.CancelamentoAgendado = 0
                    AND (a.StatusAssinatura = 'ATIVA' OR (a.StatusAssinatura IN ('EM_ATRASO','SUSPENSA')
                        AND a.ProvedorPagamento IN ('MERCADO_PAGO','FAKE') AND a.DataFimToleranciaPagamento IS NOT NULL))
                    AND NOT EXISTS (SELECT 1 FROM assinaturas.AlteracoesAgendadas d WHERE d.AssinaturaId = a.AssinaturaId
                        AND d.CanalWeb = 1 AND d.StatusAlteracao = 'AGENDADA')
                    THEN 1 ELSE 0 END) AS Disponivel
            FROM assinaturas.Assinaturas a WHERE a.UsuarioId = {usuario}
                AND a.RenovacaoAutomatica = 0 AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL','FAKE')
            """).Where(_ => elegiveis.Any());
    }

    private Task<SelecaoRenovacao?> SelecaoAsync(Guid assinatura, CancellationToken ct) => db.Database.SqlQuery<SelecaoRenovacao>($"""
        SELECT Vagas, PacoteEspacoId, AlteradaEm, Versao
        FROM assinaturas.SelecaoAdicionaisRenovacao WHERE AssinaturaId = {assinatura}
        """).SingleOrDefaultAsync(ct);

    private Task<CotacaoRenovacaoAdicionais?> CotarAsync(AssinaturaWeb assinatura, int vagas, int? pacote, CancellationToken ct) =>
        db.Database.SqlQuery<CotacaoRenovacaoAdicionais>($"""
            SELECT {assinatura.AssinaturaId} AS AssinaturaId, p.PlanoId, p.ValorMensal AS ValorPlano,
                {vagas} AS Vagas, COALESCE(v.ValorMensal, 0) * {vagas} AS ValorVagas,
                CAST({pacote} AS int) AS PacoteEspacoId, COALESCE(e.ValorMensal, 0) AS ValorEspaco,
                COALESCE(e.EspacoBytes, CONVERT(bigint, 0)) AS EspacoBytes,
                CAST({assinatura.FimPeriodoAtual} AS datetime2(3)) AS FimPeriodoAtual
            FROM assinaturas.Planos p
            LEFT JOIN assinaturas.PrecosVagasWeb v ON v.PlanoId = p.PlanoId AND v.Habilitado = 1 AND v.ValorMensal > 0
            LEFT JOIN armazenamento.PacotesEspaco e ON e.PacoteEspacoId = {pacote}
                AND e.Ativo = 1 AND e.DisponivelParaVenda = 1 AND e.ValorMensal > 0
            WHERE p.PlanoId = {assinatura.PlanoId} AND p.Ativo = 1 AND p.DisponivelParaVenda = 1
                AND p.ValorMensal IS NOT NULL AND p.Moeda = 'BRL'
                AND ({vagas} = 0 OR v.PlanoId IS NOT NULL)
                AND ({pacote} IS NULL OR (e.PacoteEspacoId IS NOT NULL AND EXISTS (
                    SELECT 1 FROM armazenamento.CotasPlano c WHERE c.CodigoPlano = p.CodigoPlano AND c.Ativa = 1)))
            """).SingleOrDefaultAsync(ct);
}
