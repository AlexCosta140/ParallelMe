using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Vidas;

// A integração com operações de escrita deverá utilizar a mesma transação
// serializável e o bloqueio do usuário. Este componente não altera contratos.
public sealed class CalculadorCapacidadeVida(ParallelMeDbContext db, TimeProvider? relogio = null)
{
    public async Task<VidaCapacidadeResponse> CalcularAsync(Guid usuarioId, CancellationToken ct = default)
    {
        var agora = (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        int? usadas = null;
        VidaCapacidadeResponse Indisponivel() => new(null, null, null, usadas, null, false, false, false);
        VidaCapacidadeResponse Resultado(int incluidas, int extras)
        {
            if (usadas is not int contagem) return Indisponivel();
            var total = checked(incluidas + extras);
            return new(incluidas, extras, total, contagem, Math.Max(0, total - contagem), contagem < total, false, true);
        }
        try
        {
        usadas = await (from p in db.ParticipantesVida.AsNoTracking()
            join v in db.Vidas.AsNoTracking() on p.VidaId equals v.VidaId
            where p.UsuarioId == usuarioId && p.Papel == PapelParticipanteVidaEnum.Proprietario
                && p.StatusParticipacao == StatusParticipacaoVidaEnum.Ativo && v.StatusVida == StatusVidaEnum.Ativa
            select v.VidaId).CountAsync(ct);
        var contratos = await db.Assinaturas.AsNoTracking().Where(a => a.UsuarioId == usuarioId &&
            (a.StatusAssinatura == "PENDENTE" || a.StatusAssinatura == "ATIVA" || a.StatusAssinatura == "EM_ATRASO" || a.StatusAssinatura == "SUSPENSA")).Take(2).ToListAsync(ct);
        if (contratos.Count > 1) return Indisponivel();
        if (contratos.Count == 0) return Resultado(0, 0);
        var a = contratos[0];
        if (a.StatusAssinatura is "PENDENTE" or "SUSPENSA") return Resultado(0, 0);
        if (a.DataInicioVigencia is null || a.DataFimPeriodoAtual is null || a.DataFimPeriodoAtual <= a.DataInicioVigencia) return Indisponivel();
        if (a.DataInicioVigencia > agora || a.DataCancelamentoEfetivo <= agora) return Resultado(0, 0);
        if (a.StatusAssinatura == "ATIVA" && a.DataFimPeriodoAtual <= agora) return Resultado(0, 0);
        if (a.StatusAssinatura == "EM_ATRASO")
        {
            if (a.DataFimToleranciaPagamento is null) return Indisponivel();
            if (a.DataFimToleranciaPagamento <= agora) return Resultado(0, 0);
        }
        var incluidas = await db.Planos.AsNoTracking().Where(p => p.PlanoId == a.PlanoId).Select(p => (int?)p.QuantidadeVidasIncluidas).SingleOrDefaultAsync(ct);
        if (incluidas is null || incluidas < 2) return Indisponivel();
        var adicionaisPotenciais = db.AssinaturasVidasAdicionais.AsNoTracking().Where(x => x.AssinaturaId == a.AssinaturaId &&
            (x.StatusAdicional == "ATIVA" || x.StatusAdicional == "CANCELAMENTO_AGENDADO") &&
            (x.DataFimVigencia == null || x.DataFimVigencia > agora) &&
            (x.DataCancelamentoEfetivo == null || x.DataCancelamentoEfetivo > agora));
        if (await adicionaisPotenciais.AnyAsync(x => x.DataInicioVigencia == null, ct)) return Indisponivel();
        var extras = await adicionaisPotenciais.CountAsync(x => x.DataInicioVigencia != null && x.DataInicioVigencia <= agora, ct);
        var web = await db.Database.SqlQuery<long>($"""
            SELECT COALESCE(SUM(CONVERT(bigint, ativos.Vagas)), 0) AS [Value]
            FROM (
                SELECT c.Vagas FROM assinaturas.ComprasVagasWeb c
                JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = c.CicloAssinaturaId
                WHERE f.AssinaturaId = {a.AssinaturaId} AND f.StatusCiclo = 'PAGO'
                    AND c.Estado = 'ATIVA' AND c.ConfirmadaEm <= {agora} AND c.ValidaAte > {agora}
                UNION ALL
                SELECT r.Vagas FROM assinaturas.AdicionaisPagosRenovacao r
                JOIN pagamentos.Transacoes t ON t.TransacaoId = r.TransacaoId
                JOIN assinaturas.CiclosAssinatura f ON f.CicloAssinaturaId = t.CicloAssinaturaId
                WHERE f.AssinaturaId = {a.AssinaturaId} AND f.StatusCiclo = 'PAGO' AND t.StatusTransacao = 'PAGA'
                    AND f.DataInicio <= {agora} AND f.DataFim > {agora}
            ) ativos
            """).SingleAsync(ct);
        if (web + extras > int.MaxValue - incluidas.Value) return Indisponivel();
        return Resultado(incluidas.Value, extras + (int)web);
        }
        catch (Microsoft.Data.SqlClient.SqlException) { return Indisponivel(); }
        catch (TimeoutException) { return Indisponivel(); }
        catch (InvalidOperationException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException or TimeoutException) { return Indisponivel(); }
    }
}
