using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed class ConsultasComerciais(ParallelMeDbContext db, TimeProvider? relogio = null) : IConsultasComerciais
{
    private const int TamanhoPagina = 30;
    private DateTime Agora => (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<PlanoCatalogo>> PlanosAsync(CancellationToken ct)
    {
        var agora = Agora;
        return await db.Database.SqlQuery<PlanoCatalogo>($"""
            SELECT p.PlanoId, p.CodigoPlano, p.Nome, p.Descricao, p.ValorMensal, p.Moeda, p.QuantidadeVidasIncluidas,
                CONVERT(bit, CASE WHEN p.DisponivelParaVenda = 1 AND p.ValorMensal IS NOT NULL THEN 1 ELSE 0 END) AS DisponivelParaVenda,
                f.QuantidadeCreditos AS FranquiaCreditos, a.EspacoBytes AS CotaArmazenamentoBytes
            FROM assinaturas.Planos p
            OUTER APPLY (
                SELECT TOP (1) f.QuantidadeCreditos FROM ia.FranquiasCreditosPlano f
                WHERE f.CodigoPlano = p.CodigoPlano AND f.Ativa = 1 AND f.DataInicioVigencia <= {agora}
                    AND (f.DataFimVigencia IS NULL OR f.DataFimVigencia > {agora})
                ORDER BY f.DataInicioVigencia DESC, f.DataCriacao DESC, f.FranquiaId
            ) f
            LEFT JOIN armazenamento.CotasPlano a ON a.CodigoPlano = p.CodigoPlano AND a.Ativa = 1
            WHERE p.Ativo = 1 ORDER BY p.OrdemExibicao, p.CodigoPlano;
            """).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PacoteCreditosCatalogo>> PacotesCreditosAsync(int pagina, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<PacoteCreditosCatalogo>("""
            SELECT PacoteCreditoId, Nome, Descricao, QuantidadeCreditos, Valor, Moeda
            FROM ia.PacotesCreditos WHERE Ativo = 1
            """).OrderBy(p => p.QuantidadeCreditos).ThenBy(p => p.PacoteCreditoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<IReadOnlyList<PacoteArmazenamentoCatalogo>> PacotesArmazenamentoAsync(int pagina, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<PacoteArmazenamentoCatalogo>("""
            SELECT PacoteEspacoId, Codigo, Nome, Descricao, EspacoBytes, ValorMensal
            FROM armazenamento.PacotesEspaco WHERE Ativo = 1 AND DisponivelParaVenda = 1
            """).OrderBy(p => p.EspacoBytes).ThenBy(p => p.PacoteEspacoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<AssinaturaUsuario?> AssinaturaAsync(Guid usuario, CancellationToken ct)
    {
        // Reutiliza os mesmos estados da assinatura corrente considerados no cálculo de capacidade das vidas.
        var assinaturas = await db.Database.SqlQuery<AssinaturaUsuario>($"""
            SELECT a.AssinaturaId, p.CodigoPlano, p.Nome AS NomePlano, a.StatusAssinatura AS Status,
                a.DataContratacao, a.DataInicioVigencia, a.DataFimPeriodoAtual, a.DataFimToleranciaPagamento,
                a.RenovacaoAutomatica, a.CancelamentoAgendado, a.DataCancelamentoEfetivo
            FROM assinaturas.Assinaturas a JOIN assinaturas.Planos p ON p.PlanoId = a.PlanoId
            WHERE a.UsuarioId = {usuario} AND a.StatusAssinatura IN ('PENDENTE', 'ATIVA', 'EM_ATRASO', 'SUSPENSA')
            """).Take(2).ToListAsync(ct);
        return Unico(assinaturas);
    }

    public async Task<SaldoCreditosUsuario> SaldoCreditosAsync(Guid usuario, CancellationToken ct)
    {
        var agora = Agora;
        var saldos = await db.Database.SqlQuery<SaldoCreditosUsuario>($"""
            SELECT c.CicloCreditoId, c.DataInicio AS InicioCiclo, c.DataFim AS FimCiclo,
                COALESCE(c.CreditosConcedidos, 0) AS CreditosConcedidos,
                COALESCE(c.CreditosRestantes, 0) AS CreditosMensaisRestantes,
                COALESCE(s.CreditosDisponiveis, 0) AS CreditosAdicionais
            FROM usuarios.Usuarios u
            LEFT JOIN ia.CiclosCreditos c ON c.UsuarioId = u.UsuarioId AND c.StatusCiclo = 'ATIVO'
                AND c.DataInicio <= {agora} AND c.DataFim > {agora}
            LEFT JOIN ia.SaldosCreditosAdicionais s ON s.UsuarioId = u.UsuarioId
            WHERE u.UsuarioId = {usuario}
            """).Take(2).ToListAsync(ct);
        return Unico(saldos) ?? throw new ParametroSistemaIndisponivelException("Saldo de créditos indisponível.");
    }

    public async Task<IReadOnlyList<ConsumoCreditosUsuario>> ConsumoAsync(Guid usuario, int pagina, CancellationToken ct) =>
        await db.Database.SqlQuery<ConsumoCreditosUsuario>($"""
            SELECT OperacaoId, StatusConsumo AS Status, CreditosReservados, CreditosConsumidos, DataInicio, DataConclusao
            FROM ia.Consumo WHERE UsuarioId = {usuario}
            """).OrderByDescending(c => c.DataInicio).ThenBy(c => c.OperacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public async Task<CotaArmazenamentoUsuario?> ArmazenamentoAsync(Guid usuario, CancellationToken ct)
    {
        var agora = Agora;
        var cotas = await db.Database.SqlQuery<CotaArmazenamentoUsuario>($"""
            SELECT InicioCiclo, FimCiclo, CotaPlanoBytes, CotaAdicionalBytes, EspacoUtilizadoBytes, EspacoReservadoBytes
            FROM armazenamento.CiclosArmazenamento
            WHERE UsuarioId = {usuario} AND StatusCiclo = 'ATIVO' AND InicioCiclo <= {agora} AND FimCiclo > {agora}
            """).Take(2).ToListAsync(ct);
        return Unico(cotas);
    }

    private IQueryable<PagamentoUsuario> Pagamentos(Guid usuario) =>
        db.Database.SqlQuery<PagamentoUsuario>($"""
            SELECT TransacaoId, TipoOrigem, StatusTransacao, Valor, Moeda, DataCriacao, DataConfirmacao
            FROM pagamentos.Transacoes WHERE UsuarioId = {usuario}
            """);

    public async Task<IReadOnlyList<PagamentoUsuario>> PagamentosAsync(Guid usuario, int pagina, CancellationToken ct) =>
        await Pagamentos(usuario).OrderByDescending(p => p.DataCriacao).ThenBy(p => p.TransacaoId)
            .Skip((pagina - 1) * TamanhoPagina).Take(TamanhoPagina).ToListAsync(ct);

    public Task<PagamentoUsuario?> PagamentoAsync(Guid usuario, Guid id, CancellationToken ct) =>
        Pagamentos(usuario).SingleOrDefaultAsync(p => p.TransacaoId == id, ct);

    private static T? Unico<T>(IReadOnlyList<T> itens) where T : class => itens.Count switch
    {
        0 => null,
        1 => itens[0],
        _ => throw new ParametroSistemaIndisponivelException("Há mais de um registro comercial vigente.")
    };
}
