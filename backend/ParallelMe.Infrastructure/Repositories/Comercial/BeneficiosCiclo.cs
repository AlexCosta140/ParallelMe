using Microsoft.EntityFrameworkCore;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

internal static class BeneficiosCiclo
{
    internal static Task<int> GerarAsync(ParallelMeDbContext db, Guid uid, Guid plano, Guid ciclo,
        DateTime inicio, DateTime fim, Guid? transacao, bool exigirCota, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT ia.CiclosCreditos (UsuarioId, IdentificadorCiclo, CodigoPlano, FranquiaId, DataInicio, DataFim,
                CreditosConcedidos, CreditosRestantes)
            SELECT {uid}, {ciclo}, p.CodigoPlano, f.FranquiaId, {inicio}, {fim},
                COALESCE(f.QuantidadeCreditos,0), COALESCE(f.QuantidadeCreditos,0)
            FROM assinaturas.Planos p OUTER APPLY (
                SELECT TOP (1) FranquiaId, QuantidadeCreditos FROM ia.FranquiasCreditosPlano
                WHERE CodigoPlano = p.CodigoPlano AND Ativa = 1 AND DataInicioVigencia <= {inicio}
                    AND (DataFimVigencia IS NULL OR DataFimVigencia > {inicio})
                ORDER BY DataInicioVigencia DESC, DataCriacao DESC, FranquiaId
            ) f WHERE p.PlanoId = {plano};

            INSERT ia.MovimentacoesCreditos (UsuarioId, CicloCreditoId, TipoMovimentacao, OrigemSaldo, Quantidade, SaldoAposMovimentacao)
            SELECT UsuarioId, CicloCreditoId, 'CONCESSAO', 'MENSAL', CreditosConcedidos, CreditosRestantes
            FROM ia.CiclosCreditos WHERE IdentificadorCiclo = {ciclo} AND CreditosConcedidos > 0;

            INSERT armazenamento.CiclosArmazenamento (UsuarioId, IdentificadorCiclo, InicioCiclo, FimCiclo,
                CotaPlanoBytes, CotaAdicionalBytes, EspacoUtilizadoBytes)
            SELECT {uid}, {ciclo.ToString("D")}, {inicio}, {fim}, c.EspacoBytes,
                COALESCE((SELECT r.EspacoBytes FROM assinaturas.AdicionaisPagosRenovacao r
                    WHERE r.TransacaoId = {transacao}), 0) +
                COALESCE((SELECT SUM(pac.EspacoBytes)
                          FROM armazenamento.AssinaturasEspaco ae
                          JOIN armazenamento.PacotesEspaco pac ON pac.PacoteEspacoId = ae.PacoteEspacoId
                          WHERE ae.UsuarioId = {uid} AND ae.StatusAssinatura IN ('ATIVA','CANCELAMENTO_AGENDADO')
                              AND ae.DataInicio <= {inicio} AND (ae.DataFimPeriodo IS NULL OR ae.DataFimPeriodo > {inicio})), 0),
                COALESCE((SELECT SUM(TamanhoBytes) FROM armazenamento.Arquivos
                          WHERE UsuarioProprietarioId = {uid} AND StatusArquivo IN ('ATIVO','NA_LIXEIRA')), 0)
            FROM armazenamento.CotasPlano c JOIN assinaturas.Planos p ON p.CodigoPlano = c.CodigoPlano
            WHERE p.PlanoId = {plano} AND c.Ativa = 1;
            IF @@ROWCOUNT <> 1 AND ({exigirCota} = 1 OR EXISTS (SELECT 1 FROM assinaturas.AdicionaisPagosRenovacao
                WHERE TransacaoId = {transacao} AND EspacoBytes > 0))
                THROW 51049, 'Cota de armazenamento da renovação exige conciliação.', 1;
            """, ct);
}
