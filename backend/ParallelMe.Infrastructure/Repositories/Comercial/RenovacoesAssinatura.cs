using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record SituacaoRenovacao(Guid AssinaturaId, Guid PlanoId, string Status, DateTime? FimPeriodoPago,
    DateTime? FimTolerancia, byte? DiaCobrancaOriginal, bool CancelamentoAgendado, bool CheckoutDisponivel);
public sealed record CicloRenovacao(Guid Id, int Numero, Guid PlanoId, DateTime Inicio, DateTime Fim, decimal Valor,
    string Moeda, string Status, DateTime? PagoEm);
public sealed record EventoRenovacao(long Id, string Evento, string? StatusAnterior, string? StatusNovo, DateTime DataEvento);
public sealed record CasoRenovacao(Guid AssinaturaId, Guid UsuarioId, Guid PlanoId, string Status,
    DateTime? FimPeriodoPago, DateTime? FimTolerancia);
public sealed record TotaisRenovacao(int EmAtraso, int Suspensas, int ToleranciasVencidas);
public sealed record PoliticaRenovacao(int ToleranciaDias, byte[] VersaoRegistro, DateTime AlteradaEm);
public sealed record ResultadoRenovacao<T>(ResultadoFinanceiro Resultado, T? Dados = default);

public sealed class RenovacoesAssinatura(ParallelMeDbContext db, TimeProvider relogio)
{
    private const string Consultar = "COMERCIAL.CONSULTAR_RENOVACOES";
    private const string Gerir = "COMERCIAL.GERIR_TOLERANCIA";

    public Task<SituacaoRenovacao?> SituacaoAsync(Guid usuario, Guid id, CancellationToken ct)
        => db.Database.SqlQuery<SituacaoRenovacao>($"""
            SELECT a.AssinaturaId, a.PlanoId, a.StatusAssinatura AS Status, a.DataFimPeriodoAtual AS FimPeriodoPago,
                a.DataFimToleranciaPagamento AS FimTolerancia, a.DiaCobrancaOriginal, a.CancelamentoAgendado,
                CONVERT(bit, CASE WHEN a.CancelamentoAgendado = 0 AND p.Ativo = 1 AND p.DisponivelParaVenda = 1
                    AND p.ValorMensal IS NOT NULL AND p.Moeda = 'BRL'
                    AND (p.ValorMensal > 0 OR a.DataFimPeriodoAtual <= {relogio.GetUtcNow().UtcDateTime})
                    AND NOT EXISTS (SELECT 1 FROM assinaturas.AlteracoesAgendadas d WHERE d.AssinaturaId = a.AssinaturaId
                        AND d.CanalWeb = 1 AND d.StatusAlteracao = 'AGENDADA')
                    AND NOT EXISTS (SELECT 1 FROM pagamentos.Transacoes t WHERE t.UsuarioId = a.UsuarioId
                        AND t.TipoOrigem = 'ASSINATURA' AND t.StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO')
                        AND t.DataExpiracao > {relogio.GetUtcNow().UtcDateTime})
                    AND (a.StatusAssinatura = 'ATIVA' OR (a.StatusAssinatura IN ('EM_ATRASO','SUSPENSA')
                        AND a.ProvedorPagamento IN ('MERCADO_PAGO','FAKE') AND a.DataFimToleranciaPagamento IS NOT NULL))
                    THEN 1 ELSE 0 END) AS CheckoutDisponivel
            FROM assinaturas.Assinaturas a JOIN assinaturas.Planos p ON p.PlanoId = a.PlanoId
            WHERE a.AssinaturaId = {id} AND a.UsuarioId = {usuario} AND a.RenovacaoAutomatica = 0
                AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL','FAKE')
            """).SingleOrDefaultAsync(ct);

    public async Task<List<CicloRenovacao>?> CiclosAsync(Guid usuario, Guid id, int pagina, CancellationToken ct)
        => await SituacaoAsync(usuario, id, ct) is null ? null :
            await Ciclos(usuario, id).OrderByDescending(c => c.Numero).ThenBy(c => c.Id)
                .Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);

    public Task<CicloRenovacao?> CicloAsync(Guid usuario, Guid id, Guid ciclo, CancellationToken ct)
        => Ciclos(usuario, id).SingleOrDefaultAsync(c => c.Id == ciclo, ct);

    public async Task<List<EventoRenovacao>?> EventosAsync(Guid usuario, Guid id, int pagina, CancellationToken ct)
    {
        if (await SituacaoAsync(usuario, id, ct) is null)
            return null;
        return await db.Database.SqlQuery<EventoRenovacao>($"""
            SELECT HistoricoAssinaturaId AS Id, TipoEvento AS Evento, StatusAnterior, StatusNovo, DataEvento
            FROM assinaturas.HistoricoAssinaturas WHERE AssinaturaId = {id} AND UsuarioId = {usuario}
            """).OrderByDescending(e => e.Id).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public Task<ResultadoRenovacao<PoliticaRenovacao>> PoliticaAsync(Guid operador, CancellationToken ct)
        => LerAsync(operador, async () => await Politica().SingleAsync(ct), ct);

    public async Task<ResultadoRenovacao<PoliticaRenovacao>> AtualizarPoliticaAsync(Guid operador, int dias, byte[] versao,
        string motivo, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await PermitidoAsync(operador, Consultar, ct) || !await PermitidoAsync(operador, Gerir, ct))
            return new(ResultadoFinanceiro.Proibido);

        var anterior = await Politica(bloquear: true).SingleAsync(ct);
        if (!anterior.VersaoRegistro.AsSpan().SequenceEqual(versao))
            return new(ResultadoFinanceiro.Conflito);
        if (anterior.ToleranciaDias == dias)
            return new(ResultadoFinanceiro.Sucesso, anterior);

        var antes = System.Text.Json.JsonSerializer.Serialize(new { anterior.ToleranciaDias });
        var depois = System.Text.Json.JsonSerializer.Serialize(new { ToleranciaDias = dias });
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.PoliticaRenovacaoWeb SET ToleranciaDias = {dias}, AlteradaEm = SYSUTCDATETIME() WHERE PoliticaId = 1;
            INSERT admin.AuditoriaAdministrativa (AdministradorUsuarioId, Acao, Modulo, Entidade, EntidadeId,
                Descricao, DadosAnteriores, DadosNovos)
            VALUES ({operador}, 'ALTERAR_TOLERANCIA', 'COMERCIAL', 'POLITICA_RENOVACAO_WEB', '1', {motivo}, {antes}, {depois});
            """, ct);
        var nova = await Politica().SingleAsync(ct);
        await tx.CommitAsync(ct);
        return new(ResultadoFinanceiro.Sucesso, nova);
    }

    public Task<ResultadoRenovacao<List<CasoRenovacao>>> CasosAsync(Guid operador, string? status, int pagina, CancellationToken ct)
        => LerAsync(operador, async () => await Casos().Where(c => status == null || c.Status == status)
            .OrderBy(c => c.FimTolerancia).ThenBy(c => c.AssinaturaId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct), ct);

    public Task<ResultadoRenovacao<CasoRenovacao>> CasoAsync(Guid operador, Guid id, CancellationToken ct)
        => LerAsync(operador, () => Casos().SingleOrDefaultAsync(c => c.AssinaturaId == id, ct), ct);

    public Task<ResultadoRenovacao<TotaisRenovacao>> TotaisAsync(Guid operador, CancellationToken ct)
        => LerAsync(operador, async () => await db.Database.SqlQuery<TotaisRenovacao>($"""
            SELECT COUNT(CASE WHEN StatusAssinatura = 'EM_ATRASO' THEN 1 END) AS EmAtraso,
                COUNT(CASE WHEN StatusAssinatura = 'SUSPENSA' THEN 1 END) AS Suspensas,
                COUNT(CASE WHEN StatusAssinatura = 'EM_ATRASO' AND DataFimToleranciaPagamento <= {relogio.GetUtcNow().UtcDateTime}
                    THEN 1 END) AS ToleranciasVencidas
            FROM assinaturas.Assinaturas WHERE ProvedorPagamento IN ('MERCADO_PAGO','FAKE') AND RenovacaoAutomatica = 0
                AND DataFimToleranciaPagamento IS NOT NULL
            """).SingleAsync(ct), ct);

    private IQueryable<CicloRenovacao> Ciclos(Guid usuario, Guid id) => db.Database.SqlQuery<CicloRenovacao>($"""
        SELECT c.CicloAssinaturaId AS Id, c.NumeroCiclo AS Numero, c.PlanoId, c.DataInicio AS Inicio, c.DataFim AS Fim,
            c.ValorCobrado AS Valor, c.Moeda, c.StatusCiclo AS Status, c.DataPagamento AS PagoEm
        FROM assinaturas.CiclosAssinatura c JOIN assinaturas.Assinaturas a ON a.AssinaturaId = c.AssinaturaId
        WHERE a.AssinaturaId = {id} AND a.UsuarioId = {usuario} AND a.RenovacaoAutomatica = 0
            AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL','FAKE')
        """);

    private IQueryable<CasoRenovacao> Casos() => db.Database.SqlQueryRaw<CasoRenovacao>("""
        SELECT AssinaturaId, UsuarioId, PlanoId, StatusAssinatura AS Status,
            DataFimPeriodoAtual AS FimPeriodoPago, DataFimToleranciaPagamento AS FimTolerancia
        FROM assinaturas.Assinaturas WHERE ProvedorPagamento IN ('MERCADO_PAGO','FAKE') AND RenovacaoAutomatica = 0
            AND StatusAssinatura IN ('EM_ATRASO','SUSPENSA') AND DataFimToleranciaPagamento IS NOT NULL
        """);

    private IQueryable<PoliticaRenovacao> Politica(bool bloquear = false) => db.Database.SqlQueryRaw<PoliticaRenovacao>(bloquear
        ? "SELECT CONVERT(int, ToleranciaDias) AS ToleranciaDias, VersaoRegistro, AlteradaEm FROM assinaturas.PoliticaRenovacaoWeb WITH (UPDLOCK,HOLDLOCK) WHERE PoliticaId = 1"
        : "SELECT CONVERT(int, ToleranciaDias) AS ToleranciaDias, VersaoRegistro, AlteradaEm FROM assinaturas.PoliticaRenovacaoWeb WHERE PoliticaId = 1");

    private async Task<ResultadoRenovacao<T>> LerAsync<T>(Guid operador, Func<Task<T?>> ler, CancellationToken ct) where T : class
    {
        if (!await PermitidoAsync(operador, Consultar, ct))
            return new(ResultadoFinanceiro.Proibido);
        var resultado = await ler();
        return resultado is null ? new(ResultadoFinanceiro.NaoEncontrado) : new(ResultadoFinanceiro.Sucesso, resultado);
    }

    private Task<bool> PermitidoAsync(Guid operador, string permissao, CancellationToken ct)
        => db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {permissao})").AnyAsync(ct);
}
