using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Comercial;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed class CancelamentoAssinatura(ParallelMeDbContext db, TimeProvider? relogio = null)
    : ICancelamentoAssinatura
{
    private DateTime Agora => (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    private const int TamanhoLote = 30;

    public sealed record EncerramentoPendente(Guid AssinaturaId, Guid UsuarioId);

    private static bool PrePaga(Assinatura assinatura) => !assinatura.RenovacaoAutomatica &&
        assinatura.ProvedorPagamento is "MERCADO_PAGO" or "PROMOCIONAL";

    public async Task<(ResultadoCancelamentoAssinatura Resultado, CancelamentoAssinaturaResponse? Assinatura)> AlterarAsync(
        Guid usuario, bool cancelar, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return (ResultadoCancelamentoAssinatura.NaoEncontrada, null);

        var assinatura = await db.Assinaturas.AsNoTracking().SingleOrDefaultAsync(a => a.UsuarioId == usuario &&
            (a.StatusAssinatura == "ATIVA" || a.StatusAssinatura == "PENDENTE" ||
             a.StatusAssinatura == "EM_ATRASO" || a.StatusAssinatura == "SUSPENSA"), ct);
        if (assinatura is null)
            return (ResultadoCancelamentoAssinatura.NaoEncontrada, null);

        var agora = Agora;
        if (!PrePaga(assinatura) || assinatura.StatusAssinatura != "ATIVA" ||
            assinatura.DataFimPeriodoAtual is not DateTime fim || fim <= agora)
            return (ResultadoCancelamentoAssinatura.Conflito, null);

        if (assinatura.CancelamentoAgendado == cancelar)
            return (ResultadoCancelamentoAssinatura.Sucesso, Resposta(assinatura, fim));

        if (cancelar && await TemCheckoutAbertoAsync(usuario, agora, ct))
            return (ResultadoCancelamentoAssinatura.Conflito, null);

        DateTime? efetivo = cancelar ? fim : null;
        DateTime? solicitacao = cancelar ? agora : null;
        var id = assinatura.AssinaturaId;
        var evento = cancelar ? "CANCELAMENTO_AGENDADO" : "CANCELAMENTO_DESFEITO";
        await db.Assinaturas.Where(a => a.AssinaturaId == id && a.UsuarioId == usuario).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.CancelamentoAgendado, cancelar)
            .SetProperty(a => a.DataSolicitacaoCancelamento, solicitacao)
            .SetProperty(a => a.DataCancelamentoEfetivo, efetivo)
            .SetProperty(a => a.DataAlteracao, agora), ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior,
                StatusNovo, ResponsavelUsuarioId, DataEvento)
            VALUES ({id}, {usuario}, {evento}, 'ATIVA', 'ATIVA', {usuario}, {agora});
            """, ct);
        await tx.CommitAsync(ct);

        assinatura.CancelamentoAgendado = cancelar;
        assinatura.DataCancelamentoEfetivo = efetivo;
        return (ResultadoCancelamentoAssinatura.Sucesso, Resposta(assinatura, fim));
    }

    private static CancelamentoAssinaturaResponse Resposta(Assinatura assinatura, DateTime fim) =>
        new(assinatura.AssinaturaId, assinatura.CancelamentoAgendado, DateTime.SpecifyKind(fim, DateTimeKind.Utc),
            assinatura.DataCancelamentoEfetivo is DateTime efetivo ? DateTime.SpecifyKind(efetivo, DateTimeKind.Utc) : null);

    public async Task<IReadOnlyList<EncerramentoPendente>> ListarVencidasAsync(CancellationToken ct)
    {
        var agora = Agora;
        return await db.Database.SqlQuery<EncerramentoPendente>($"""
            SELECT TOP ({TamanhoLote}) a.AssinaturaId, a.UsuarioId
            FROM assinaturas.Assinaturas a
            WHERE a.StatusAssinatura = 'ATIVA' AND a.RenovacaoAutomatica = 0
                AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL') AND a.DataFimPeriodoAtual <= {agora}
                AND NOT EXISTS (SELECT 1 FROM pagamentos.Transacoes p
                    WHERE p.UsuarioId = a.UsuarioId AND p.TipoOrigem = 'ASSINATURA'
                      AND p.StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO') AND p.DataExpiracao > {agora})
            ORDER BY a.DataFimPeriodoAtual, a.AssinaturaId
            """).ToListAsync(ct);
    }

    public async Task<bool> EncerrarAsync(EncerramentoPendente pendente, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // O encerramento também se aplica a uma conta suspensa ou bloqueada.
        if (await db.Usuarios.FromSqlInterpolated($"""
            SELECT * FROM usuarios.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE UsuarioId = {pendente.UsuarioId}
            """).AsNoTracking().SingleOrDefaultAsync(ct) is null)
            return false;

        var assinatura = await db.Assinaturas.AsNoTracking().SingleOrDefaultAsync(a =>
            a.AssinaturaId == pendente.AssinaturaId && a.UsuarioId == pendente.UsuarioId, ct);
        var agora = Agora;
        if (assinatura is null || assinatura.StatusAssinatura != "ATIVA" || !PrePaga(assinatura) ||
            assinatura.DataFimPeriodoAtual is not DateTime fim || fim > agora ||
            await TemCheckoutAbertoAsync(pendente.UsuarioId, agora, ct))
            return false;

        var status = assinatura.CancelamentoAgendado ? "CANCELADA" : "ENCERRADA";
        var id = assinatura.AssinaturaId;
        var usuario = assinatura.UsuarioId;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.Assinaturas SET StatusAssinatura = {status}, CancelamentoAgendado = 0,
                DataCancelamentoEfetivo = CASE WHEN {status} = 'CANCELADA' THEN {fim} ELSE NULL END,
                DataAlteracao = {agora} WHERE AssinaturaId = {id};

            UPDATE assinaturas.CiclosAssinatura SET StatusCiclo = 'ENCERRADO'
            WHERE AssinaturaId = {id} AND StatusCiclo = 'PAGO' AND DataFim <= {agora};

            UPDATE c SET StatusCiclo = 'ENCERRADO', DataEncerramento = {agora}
            FROM ia.CiclosCreditos c JOIN assinaturas.CiclosAssinatura a ON a.IdentificadorCiclo = c.IdentificadorCiclo
            WHERE a.AssinaturaId = {id} AND c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO' AND c.DataFim <= {agora};

            UPDATE c SET StatusCiclo = 'ENCERRADO'
            FROM armazenamento.CiclosArmazenamento c JOIN assinaturas.CiclosAssinatura a
                ON TRY_CONVERT(uniqueidentifier, c.IdentificadorCiclo) = a.IdentificadorCiclo
            WHERE a.AssinaturaId = {id} AND c.UsuarioId = {usuario} AND c.StatusCiclo = 'ATIVO' AND c.FimCiclo <= {agora};

            INSERT assinaturas.HistoricoAssinaturas
                (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior, StatusNovo, DataEvento)
            VALUES ({id}, {usuario}, 'FIM_PERIODO_PAGO', 'ATIVA', {status}, {agora});
            """, ct);
        await VidasSemAssinatura.InativarAsync(db, usuario, agora, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private Task<bool> TemCheckoutAbertoAsync(Guid usuario, DateTime agora, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM pagamentos.Transacoes
            WHERE TipoOrigem = 'ASSINATURA' AND UsuarioId = {usuario}
                AND StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO') AND DataExpiracao > {agora}
            """).AnyAsync(ct);
}
