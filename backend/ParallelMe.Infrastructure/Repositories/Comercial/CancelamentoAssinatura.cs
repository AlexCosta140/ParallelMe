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
            CROSS JOIN assinaturas.PoliticaRenovacaoWeb politica
            WHERE a.RenovacaoAutomatica = 0 AND a.ProvedorPagamento IN ('MERCADO_PAGO','PROMOCIONAL')
                AND ((a.StatusAssinatura = 'ATIVA' AND a.DataFimPeriodoAtual <= {agora}
                    AND ((a.ProvedorPagamento = 'MERCADO_PAGO' AND a.CancelamentoAgendado = 0 AND politica.ToleranciaDias > 0)
                        OR NOT EXISTS (SELECT 1 FROM pagamentos.Transacoes p
                            WHERE p.UsuarioId = a.UsuarioId AND p.TipoOrigem = 'ASSINATURA'
                            AND p.StatusTransacao IN ('CRIADA','AGUARDANDO_PAGAMENTO') AND p.DataExpiracao > {agora})))
                    OR (a.StatusAssinatura = 'EM_ATRASO' AND a.ProvedorPagamento = 'MERCADO_PAGO'
                        AND a.DataFimToleranciaPagamento <= {agora}))
            ORDER BY COALESCE(a.DataFimToleranciaPagamento, a.DataFimPeriodoAtual), a.AssinaturaId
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
        if (assinatura is null || !PrePaga(assinatura) ||
            assinatura.DataFimPeriodoAtual is not DateTime fim || fim > agora)
            return false;

        var id = assinatura.AssinaturaId;
        var usuario = assinatura.UsuarioId;
        var anterior = assinatura.StatusAssinatura;
        string status;
        string evento;
        DateTime? tolerancia = assinatura.DataFimToleranciaPagamento;
        if (anterior == "EM_ATRASO")
        {
            if (assinatura.ProvedorPagamento != "MERCADO_PAGO" || tolerancia is null || tolerancia > agora)
                return false;
            status = "SUSPENSA";
            evento = "FIM_TOLERANCIA_PAGAMENTO";
        }
        else if (anterior == "ATIVA")
        {
            var dias = assinatura.ProvedorPagamento == "MERCADO_PAGO" && !assinatura.CancelamentoAgendado
                ? await db.Database.SqlQueryRaw<int>("SELECT CONVERT(int, ToleranciaDias) AS [Value] FROM assinaturas.PoliticaRenovacaoWeb WHERE PoliticaId = 1")
                    .SingleAsync(ct) : 0;
            if (dias > 0)
            {
                tolerancia = fim.AddDays(dias);
                status = tolerancia > agora ? "EM_ATRASO" : "SUSPENSA";
                evento = status == "EM_ATRASO" ? "INICIO_TOLERANCIA_PAGAMENTO" : "FIM_TOLERANCIA_PAGAMENTO";
            }
            else
            {
                if (await TemCheckoutAbertoAsync(usuario, agora, ct))
                    return false;
                status = assinatura.CancelamentoAgendado ? "CANCELADA" : "ENCERRADA";
                evento = "FIM_PERIODO_PAGO";
            }
        }
        else
            return false;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.Assinaturas SET StatusAssinatura = {status}, CancelamentoAgendado = 0,
                DataCancelamentoEfetivo = CASE WHEN {status} = 'CANCELADA' THEN {fim} ELSE NULL END,
                DataFimToleranciaPagamento = {tolerancia}, DataAlteracao = {agora} WHERE AssinaturaId = {id};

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
            VALUES ({id}, {usuario}, {evento}, {anterior}, {status}, {agora});
            """, ct);
        if (status != "EM_ATRASO")
            await VidasSemAssinatura.InativarAsync(db, usuario, agora, ct);
        if (status is "EM_ATRASO" or "SUSPENSA")
            await ParallelMe.Infrastructure.Repositories.Notificacoes.NotificacaoInterna.CriarAsync(db, usuario,
                "RENOVACAO_ASSINATURA", status == "EM_ATRASO" ? "Renovação pendente" : "Assinatura suspensa",
                status == "EM_ATRASO" ? "Consulte seu prazo de tolerância e renove sua assinatura." :
                    "O prazo de tolerância terminou. Você pode regularizar sua assinatura pelo checkout.",
                $"assinatura:{id:N}:{fim.Ticks}:{status}", ct);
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
