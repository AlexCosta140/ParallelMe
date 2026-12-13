using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record OpcaoDowngrade(Guid PlanoId, string Codigo, string Nome, decimal ValorMensal, string Moeda,
    short VidasIncluidas, long CotaBaseBytes, DateTimeOffset AplicarEm);
public sealed record ImpactoDowngrade(OpcaoDowngrade Opcao, int VidasAtivas, int AdicionaisNoInicio, int VidasExcedentes);
public sealed record DowngradeWeb(Guid Id, Guid AssinaturaId, Guid PlanoAtualId, Guid PlanoDestinoId,
    string Status, DateTimeOffset AplicarEm, DateTimeOffset SolicitadoEm, DateTimeOffset? AplicadoEm,
    DateTimeOffset? CanceladoEm, bool CheckoutEmitido);
public sealed record TotaisDowngradesWeb(int Agendados, int DisponiveisParaCheckout, int ComCheckoutEmitido, int Aplicados);

public sealed class DowngradesWeb(ParallelMeDbContext db)
{
    internal static Task<bool> PendenteAsync(ParallelMeDbContext db, Guid assinatura, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM assinaturas.AlteracoesAgendadas
            WHERE AssinaturaId = {assinatura} AND CanalWeb = 1 AND StatusAlteracao = 'AGENDADA'
            """).AnyAsync(ct);

    internal static Task<bool> CatalogoValidoAsync(ParallelMeDbContext db, Guid origem, Guid destino, decimal valor, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM assinaturas.Planos p
            JOIN assinaturas.Planos atual ON atual.PlanoId = {origem} AND atual.CodigoPlano > p.CodigoPlano
            JOIN armazenamento.CotasPlano c ON c.CodigoPlano = p.CodigoPlano AND c.Ativa = 1
            WHERE p.PlanoId = {destino} AND p.Ativo = 1 AND p.DisponivelParaVenda = 1 AND p.Moeda = 'BRL'
                AND atual.Moeda = p.Moeda AND p.ValorMensal = {valor} AND p.ValorMensal <= atual.ValorMensal
            """).AnyAsync(ct);

    public Task<List<OpcaoDowngrade>> OpcoesAsync(Guid usuario, Guid assinatura, CancellationToken ct)
        => Opcoes(usuario, assinatura).OrderBy(o => o.Codigo).ToListAsync(ct);

    public async Task<ImpactoDowngrade?> ImpactoAsync(Guid usuario, Guid assinatura, Guid plano, CancellationToken ct)
    {
        var opcao = await Opcoes(usuario, assinatura).SingleOrDefaultAsync(o => o.PlanoId == plano, ct);
        if (opcao is null)
            return null;
        var inicio = opcao.AplicarEm.UtcDateTime;
        var adicionais = await db.AssinaturasVidasAdicionais.AsNoTracking()
            .CountAsync(a => a.AssinaturaId == assinatura &&
                (a.StatusAdicional == "ATIVA" || a.StatusAdicional == "CANCELAMENTO_AGENDADO") && a.DataInicioVigencia <= inicio &&
                (a.DataFimVigencia == null || a.DataFimVigencia > inicio) &&
                (a.DataCancelamentoEfetivo == null || a.DataCancelamentoEfetivo > inicio), ct);
        var ativas = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM vidas.Participantes p JOIN vidas.Vidas v ON v.VidaId = p.VidaId
            WHERE p.UsuarioId = {usuario} AND p.Papel = 1 AND p.StatusParticipacao = 1 AND v.StatusVida = 1
            """).SingleAsync(ct);
        return new(opcao, ativas, adicionais, Math.Max(0, ativas - opcao.VidasIncluidas - adicionais));
    }

    public async Task<(ResultadoFinanceiro, DowngradeWeb?)> AgendarAsync(Guid usuario, Guid assinatura, Guid plano,
        Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return (ResultadoFinanceiro.NaoEncontrado, null);
        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM assinaturas.AlteracoesAgendadas WITH (UPDLOCK,HOLDLOCK) WHERE AlteracaoAgendadaId = {id}
            """).AnyAsync(ct))
        {
            var anterior = await DoTitular(usuario, assinatura).SingleOrDefaultAsync(x => x.Id == id, ct);
            return anterior?.PlanoDestinoId == plano
                ? (ResultadoFinanceiro.Sucesso, anterior) : (ResultadoFinanceiro.Conflito, null);
        }
        var atual = await db.Assinaturas.AsNoTracking().SingleOrDefaultAsync(a => a.UsuarioId == usuario &&
            a.AssinaturaId == assinatura, ct);
        if (atual is null)
            return (ResultadoFinanceiro.NaoEncontrado, null);
        var opcao = await Opcoes(usuario, assinatura).SingleOrDefaultAsync(o => o.PlanoId == plano, ct);
        if (opcao is null || await PendenteAsync(db, assinatura, ct) ||
            await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM pagamentos.Transacoes WHERE UsuarioId = {usuario} AND TipoOrigem = 'ASSINATURA'
                    AND StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO') AND DataExpiracao > SYSUTCDATETIME()
                """).AnyAsync(ct))
            return (ResultadoFinanceiro.Conflito, null);

        var aplicarEm = opcao.AplicarEm.UtcDateTime;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT assinaturas.AlteracoesAgendadas (AlteracaoAgendadaId, AssinaturaId, PlanoAtualId, PlanoDestinoId,
                TipoAlteracao, AplicarEm, SolicitadaPorUsuarioId, CanalWeb)
            VALUES ({id}, {assinatura}, {atual.PlanoId}, {plano}, 'DOWNGRADE', {aplicarEm}, {usuario}, 1);
            INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, PlanoAnteriorId, PlanoNovoId, ResponsavelUsuarioId)
            VALUES ({assinatura}, {usuario}, 'DOWNGRADE_AGENDADO', {atual.PlanoId}, {plano}, {usuario});
            """, ct);
        var registro = await DoTitular(usuario, assinatura).SingleAsync(x => x.Id == id, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, registro);
    }

    public async Task<ResultadoFinanceiro> CancelarAsync(Guid usuario, Guid assinatura, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return ResultadoFinanceiro.NaoEncontrado;
        var atual = await DoTitular(usuario, assinatura).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (atual is null)
            return ResultadoFinanceiro.NaoEncontrado;
        if (atual.Status == "CANCELADA")
            return ResultadoFinanceiro.Sucesso;
        if (atual.Status != "AGENDADA" || atual.CheckoutEmitido)
            return ResultadoFinanceiro.Conflito;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.AlteracoesAgendadas SET StatusAlteracao = 'CANCELADA', DataCancelamento = SYSUTCDATETIME()
            WHERE AlteracaoAgendadaId = {id};
            INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, PlanoAnteriorId, PlanoNovoId, ResponsavelUsuarioId)
            VALUES ({assinatura}, {usuario}, 'DOWNGRADE_CANCELADO', {atual.PlanoAtualId}, {atual.PlanoDestinoId}, {usuario});
            """, ct);
        await tx.CommitAsync(ct);
        return ResultadoFinanceiro.Sucesso;
    }

    public Task<List<DowngradeWeb>> HistoricoAsync(Guid usuario, Guid assinatura, int pagina, CancellationToken ct)
        => DoTitular(usuario, assinatura).OrderByDescending(x => x.SolicitadoEm).ThenBy(x => x.Id)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<DowngradeWeb?> ObterAsync(Guid usuario, Guid assinatura, Guid id, CancellationToken ct)
        => DoTitular(usuario, assinatura).SingleOrDefaultAsync(x => x.Id == id, ct);

    public Task<List<DowngradeWeb>> FilaAsync(int pagina, CancellationToken ct)
        => Solicitacoes().Where(x => x.Status == "AGENDADA").OrderBy(x => x.AplicarEm).ThenBy(x => x.Id)
            .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<DowngradeWeb?> RegistroAsync(Guid id, CancellationToken ct)
        => Solicitacoes().SingleOrDefaultAsync(x => x.Id == id, ct);

    public Task<TotaisDowngradesWeb> ResumoAsync(CancellationToken ct)
        => db.Database.SqlQueryRaw<TotaisDowngradesWeb>("""
            SELECT COUNT(CASE WHEN a.StatusAlteracao = 'AGENDADA' THEN 1 END) AS Agendados,
                COUNT(CASE WHEN a.StatusAlteracao = 'AGENDADA' AND a.AplicarEm <= SYSUTCDATETIME() THEN 1 END) AS DisponiveisParaCheckout,
                COUNT(CASE WHEN a.StatusAlteracao = 'AGENDADA' AND t.CheckoutEmitido = 1 THEN 1 END) AS ComCheckoutEmitido,
                COUNT(CASE WHEN a.StatusAlteracao = 'APLICADA' THEN 1 END) AS Aplicados
            FROM assinaturas.AlteracoesAgendadas a
            OUTER APPLY (SELECT TOP (1) 1 AS CheckoutEmitido FROM pagamentos.Transacoes t
                WHERE t.AlteracaoPlanoId = a.AlteracaoAgendadaId) t
            WHERE a.CanalWeb = 1
            """).SingleAsync(ct);

    public Task<bool> PodeConsultarAsync(Guid uid, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({uid}, 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO')
            """).AnyAsync(ct);

    internal static IQueryable<DowngradeWeb> Solicitacoes(ParallelMeDbContext db) => db.Database.SqlQueryRaw<DowngradeWeb>("""
        SELECT a.AlteracaoAgendadaId AS Id, a.AssinaturaId, a.PlanoAtualId, a.PlanoDestinoId, a.StatusAlteracao AS Status,
            TODATETIMEOFFSET(a.AplicarEm, '+00:00') AS AplicarEm, TODATETIMEOFFSET(a.DataSolicitacao, '+00:00') AS SolicitadoEm,
            TODATETIMEOFFSET(a.DataAplicacao, '+00:00') AS AplicadoEm, TODATETIMEOFFSET(a.DataCancelamento, '+00:00') AS CanceladoEm,
            CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM pagamentos.Transacoes t WHERE t.AlteracaoPlanoId = a.AlteracaoAgendadaId)
                THEN 1 ELSE 0 END) AS CheckoutEmitido
        FROM assinaturas.AlteracoesAgendadas a WHERE a.CanalWeb = 1 AND a.TipoAlteracao = 'DOWNGRADE'
        """);

    private IQueryable<DowngradeWeb> Solicitacoes() => Solicitacoes(db);

    private IQueryable<DowngradeWeb> DoTitular(Guid usuario, Guid assinatura)
        => Solicitacoes().Where(x => x.AssinaturaId == assinatura &&
            db.Assinaturas.Any(a => a.AssinaturaId == assinatura && a.UsuarioId == usuario));

    private IQueryable<OpcaoDowngrade> Opcoes(Guid usuario, Guid assinatura) => db.Database.SqlQuery<OpcaoDowngrade>($"""
        SELECT p.PlanoId, p.CodigoPlano AS Codigo, p.Nome, p.ValorMensal, p.Moeda, p.QuantidadeVidasIncluidas AS VidasIncluidas,
            c.EspacoBytes AS CotaBaseBytes, TODATETIMEOFFSET(a.DataFimPeriodoAtual, '+00:00') AS AplicarEm
        FROM assinaturas.Assinaturas a JOIN assinaturas.Planos atual ON atual.PlanoId = a.PlanoId
        JOIN assinaturas.Planos p ON p.CodigoPlano < atual.CodigoPlano AND p.ValorMensal <= atual.ValorMensal
        JOIN armazenamento.CotasPlano c ON c.CodigoPlano = p.CodigoPlano AND c.Ativa = 1
        WHERE a.AssinaturaId = {assinatura} AND a.UsuarioId = {usuario} AND a.StatusAssinatura = 'ATIVA'
            AND a.RenovacaoAutomatica = 0 AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL','FAKE')
            AND a.CancelamentoAgendado = 0 AND a.DataFimPeriodoAtual > SYSUTCDATETIME()
            AND p.Ativo = 1 AND p.DisponivelParaVenda = 1 AND p.Moeda = 'BRL' AND atual.Moeda = p.Moeda
        """);
}
