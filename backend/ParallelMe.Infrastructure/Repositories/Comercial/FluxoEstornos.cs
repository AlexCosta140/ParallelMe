using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed partial class FluxoPagamentos
{
    private const string PermissaoEstorno = "FINANCEIRO.ESTORNAR";
    private sealed record Estorno(Guid ReembolsoId, Guid TransacaoId, decimal Valor, string StatusReembolso,
        string? ReferenciaExterna);

    private IQueryable<Estorno> Estornos() => db.Database.SqlQueryRaw<Estorno>("""
        SELECT ReembolsoId, TransacaoId, Valor, StatusReembolso, ReferenciaExterna FROM pagamentos.Reembolsos
        """);

    public Task<(ResultadoFinanceiro Resultado, EstornoResponse? Estorno)> EstornarAsync(
        Guid operador, Guid transacao, EstornoRequest dados, CancellationToken ct)
        => EstornarAsync(operador, transacao, dados, false, ct);

    public Task<(ResultadoFinanceiro Resultado, EstornoResponse? Estorno)> EstornarAdicionalEmConciliacaoAsync(
        Guid operador, Guid transacao, Guid idempotencia, string motivo, CancellationToken ct)
        => EstornarAsync(operador, transacao, new() { Idempotencia = idempotencia, Motivo = motivo }, true, ct);

    private async Task<(ResultadoFinanceiro Resultado, EstornoResponse? Estorno)> EstornarAsync(
        Guid operador, Guid transacao, EstornoRequest dados, bool exigeCaso, CancellationToken ct)
    {
        var (resultado, pedido, estorno) = await PrepararEstornoAsync(operador, transacao, dados, exigeCaso, ct);
        if (pedido is null || estorno is null)
            return (resultado, null);

        if (estorno.StatusReembolso is not ("SOLICITADO" or "PROCESSANDO"))
            return (ResultadoFinanceiro.Sucesso, new(estorno.ReembolsoId, estorno.StatusReembolso, estorno.Valor));

        if (!long.TryParse(pedido.ReferenciaExterna, NumberStyles.None, CultureInfo.InvariantCulture, out var pagamento))
            throw new ParametroSistemaIndisponivelException("Referência de pagamento indisponível.");

        var remoto = long.TryParse(estorno.ReferenciaExterna, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? await mercadoPago.ConsultarEstornoAsync(pagamento, id, ct)
            : await mercadoPago.EstornarAsync(pagamento, estorno.ReembolsoId, estorno.Valor, ct);

        if (remoto.Valor != estorno.Valor || (id > 0 && remoto.Id != id) || remoto.Id <= 0)
            throw new ParametroSistemaIndisponivelException("Valor ou referência de estorno exige conciliação.");

        var status = await AplicarEstornoAsync(pedido, estorno, remoto, ct);
        return (ResultadoFinanceiro.Sucesso, new(estorno.ReembolsoId, status, estorno.Valor));
    }

    private async Task ConciliarEstornosPendentesAsync(Guid transacao, long pagamento, CancellationToken ct)
    {
        var estorno = await Estornos().SingleOrDefaultAsync(r => r.TransacaoId == transacao &&
            r.StatusReembolso == "PROCESSANDO" && r.ReferenciaExterna != null, ct);
        if (estorno is null)
            return;
        if (!long.TryParse(estorno.ReferenciaExterna, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            throw new ParametroSistemaIndisponivelException("Referência de estorno inválida.");

        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == transacao, ct);
        if (pedido.ReferenciaExterna != pagamento.ToString(CultureInfo.InvariantCulture))
            throw new ParametroSistemaIndisponivelException("O estorno exige conciliação.");

        var remoto = await mercadoPago.ConsultarEstornoAsync(pagamento, id, ct);
        if (remoto.Id != id || remoto.Valor != estorno.Valor)
            throw new ParametroSistemaIndisponivelException("Valor ou referência de estorno exige conciliação.");
        await AplicarEstornoAsync(pedido, estorno, remoto, ct);
    }

    private async Task<(ResultadoFinanceiro Resultado, Pedido? Pedido, Estorno? Estorno)> PrepararEstornoAsync(
        Guid operador, Guid transacao, EstornoRequest dados, bool exigeCaso, CancellationToken ct)
    {
        var chave = $"{operador:N}:{dados.Idempotencia:N}";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {PermissaoEstorno})
            """).AnyAsync(ct))
            return (ResultadoFinanceiro.Proibido, null, null);

        if (exigeCaso && !await ConciliacaoAdicionais.PodeGerirAsync(db, operador, ct))
            return (ResultadoFinanceiro.Proibido, null, null);

        var provedor = await Provedores(mercadoPago.Ambiente, false).SingleOrDefaultAsync(ct);
        var original = await Pedidos().SingleOrDefaultAsync(p => p.TransacaoId == transacao &&
            p.ProvedorPagamentoId == provedor, ct);
        if (original is null)
            return (ResultadoFinanceiro.NaoEncontrado, null, null);
        await BloquearContaPagamentoAsync(original.UsuarioId, ct);
        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == transacao, ct);
        if (exigeCaso)
        {
            var resultado = await ConciliacaoAdicionais.ValidarEstornoAsync(db, operador, transacao, ct);
            if (resultado != ResultadoFinanceiro.Sucesso)
                return (resultado, null, null);
        }

        var valor = exigeCaso ? pedido.Valor : dados.Valor;
        var id = await db.Database.SqlQuery<Guid>($"""
            SELECT ReembolsoId AS [Value] FROM pagamentos.Reembolsos WHERE ChaveIdempotencia = {chave}
            """).SingleOrDefaultAsync(ct);
        if (id != Guid.Empty)
        {
            var existente = await Estornos().SingleAsync(r => r.ReembolsoId == id, ct);
            return existente.TransacaoId == transacao && existente.Valor == valor
                ? (ResultadoFinanceiro.Sucesso, pedido, existente) : (ResultadoFinanceiro.Conflito, null, null);
        }

        if (pedido.ReferenciaExterna is null || pedido.StatusTransacao is not ("PAGA" or "ESTORNO_PARCIAL") ||
            pedido.TipoOrigem is not ("ASSINATURA" or "CREDITOS" or "ARMAZENAMENTO" or "VIDA_ADICIONAL") ||
            await Estornos().AnyAsync(r => r.TransacaoId == transacao &&
                (r.StatusReembolso == "SOLICITADO" || r.StatusReembolso == "PROCESSANDO"), ct))
            return (ResultadoFinanceiro.Conflito, null, null);

        if (pedido.TipoOrigem == "VIDA_ADICIONAL" && !await db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM assinaturas.ComprasVagasWeb WHERE TransacaoId = {transacao}
            """).AnyAsync(ct))
            return (ResultadoFinanceiro.Conflito, null, null);

        var total = await Estornos().Where(r => r.TransacaoId == transacao && r.StatusReembolso == "CONCLUIDO")
            .SumAsync(r => r.Valor, ct);
        if (valor > pedido.Valor - total || (pedido.TipoOrigem is ("ARMAZENAMENTO" or "VIDA_ADICIONAL") && valor != pedido.Valor))
            return (ResultadoFinanceiro.Conflito, null, null);

        var upgrade = pedido.TipoOrigem == "ASSINATURA" ? await UpgradeAsync(transacao, ct) : null;
        if (upgrade is not null && (upgrade.Estado == "AGUARDANDO" || valor != pedido.Valor))
            return (ResultadoFinanceiro.Conflito, null, null);

        if (pedido.TipoOrigem == "ASSINATURA" && upgrade is null)
        {
            // Para uma mensalidade, apenas o ciclo pago mais recente admite estorno integral.
            var ultimo = await db.Database.SqlQuery<Guid>($"""
                SELECT TOP (1) CicloAssinaturaId AS [Value] FROM assinaturas.CiclosAssinatura
                WHERE AssinaturaId = {pedido.AssinaturaId} AND StatusCiclo IN ('PAGO','ENCERRADO')
                ORDER BY NumeroCiclo DESC
                """).ToListAsync(ct);
            if (pedido.CicloAssinaturaId is null || ultimo.Count != 1 || ultimo[0] != pedido.CicloAssinaturaId ||
                valor != pedido.Valor || await TemUpgradeAplicadoAsync(pedido.CicloAssinaturaId.Value, ct) ||
                await Pedidos().AnyAsync(p => p.UsuarioId == pedido.UsuarioId &&
                    p.TipoOrigem == "ASSINATURA" && (p.StatusTransacao == "CRIADA" || p.StatusTransacao == "AGUARDANDO_PAGAMENTO") &&
                    p.DataExpiracao > DateTime.UtcNow, ct))
                return (ResultadoFinanceiro.Conflito, null, null);
        }

        id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.Reembolsos (ReembolsoId, TransacaoId, ChaveIdempotencia, Valor, Motivo, SolicitadoPorUsuarioId)
            VALUES ({id}, {transacao}, {chave}, {valor}, {dados.Motivo?.Trim()}, {operador});
            """, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, pedido, new(id, transacao, valor, "SOLICITADO", null));
    }

    private async Task<string> AplicarEstornoAsync(Pedido pedido, Estorno estorno, EstornoMercadoPago remoto, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await BloquearContaPagamentoAsync(pedido.UsuarioId, ct);
        var atual = await Estornos().SingleAsync(r => r.ReembolsoId == estorno.ReembolsoId, ct);
        if (atual.StatusReembolso is not ("SOLICITADO" or "PROCESSANDO"))
            return atual.StatusReembolso;
        var referencia = remoto.Id.ToString(CultureInfo.InvariantCulture);
        if (atual.ReferenciaExterna is not null && atual.ReferenciaExterna != referencia)
            throw new ParametroSistemaIndisponivelException("Referência do estorno exige conciliação.");
        var status = remoto.Status switch
        {
            "approved" => "CONCLUIDO",
            "rejected" => "RECUSADO",
            "cancelled" => "CANCELADO",
            _ => "PROCESSANDO"
        };
        var agora = DateTime.UtcNow;
        DateTime? conclusao = status == "PROCESSANDO" ? null : agora;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE pagamentos.Reembolsos SET StatusReembolso = {status}, ReferenciaExterna = {referencia},
                DataConclusao = {conclusao} WHERE ReembolsoId = {atual.ReembolsoId};
            """, ct);

        if (status == "CONCLUIDO")
        {
            pedido = await Pedidos().SingleAsync(p => p.TransacaoId == estorno.TransacaoId, ct);
            var total = await Estornos().Where(r => r.TransacaoId == pedido.TransacaoId && r.StatusReembolso == "CONCLUIDO")
                .SumAsync(r => r.Valor, ct);
            if (total > pedido.Valor)
                throw new ParametroSistemaIndisponivelException("Total de estornos exige conciliação.");

            if (pedido.TipoOrigem == "CREDITOS")
                await EstornarCreditosAsync(pedido, total, estorno.Valor, ct);
            else if (pedido.TipoOrigem == "VIDA_ADICIONAL")
                await ComprasVagasWeb.EstornarAsync(db, pedido.UsuarioId, pedido.TransacaoId, agora, ct);
            else if (pedido.TipoOrigem == "ARMAZENAMENTO")
                await ComprasEspacoWeb.EstornarAsync(db, pedido.UsuarioId, pedido.TransacaoId, agora, ct);
            else
            {
                var upgrade = await UpgradeAsync(pedido.TransacaoId, ct);
                if (upgrade is null)
                    await EstornarCicloAsync(pedido, agora, ct);
                else if (upgrade.Estado == "APLICADO")
                    await ReverterUpgradeAsync(pedido, upgrade, agora, ct);
            }

            var estado = total == pedido.Valor ? "ESTORNADA" : "ESTORNO_PARCIAL";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE pagamentos.Transacoes SET StatusTransacao = {estado}, DataAlteracao = {agora}
                WHERE TransacaoId = {pedido.TransacaoId};
                INSERT pagamentos.HistoricoTransacoes (TransacaoId, StatusAnterior, StatusNovo, Evento, DataEvento)
                VALUES ({pedido.TransacaoId}, {pedido.StatusTransacao}, {estado}, 'ESTORNO', {agora});
                """, ct);
        }

        await tx.CommitAsync(ct);
        return status;
    }

    private async Task EstornarCreditosAsync(Pedido pedido, decimal total, decimal valorAtual, CancellationToken ct)
    {
        var compra = pedido.TransacaoId;
        var creditos = await db.Database.SqlQuery<long>($"""
            SELECT QuantidadeCreditos AS [Value] FROM ia.ComprasCreditos
            WHERE CompraCreditoId = {compra} AND UsuarioId = {pedido.UsuarioId} AND StatusPagamento = 'CONFIRMADO'
            """).SingleAsync(ct);
        // Cálculo acumulado evita saldo residual com múltiplos estornos parciais.
        var precoEmCentavos = (long)(pedido.Valor * 100);
        var devolvidos = (long)((BigInteger)creditos * (long)(total * 100) / precoEmCentavos);
        var jaDevolvidos = (long)((BigInteger)creditos * (long)((total - valorAtual) * 100) / precoEmCentavos);
        var quantidade = devolvidos - jaDevolvidos;
        if (quantidade > 0)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = CreditosDisponiveis - {quantidade},
                    DataAlteracao = SYSUTCDATETIME() WHERE UsuarioId = {pedido.UsuarioId};
                IF @@ROWCOUNT <> 1 THROW 51012, 'Saldo adicional inconsistente.', 1;
                INSERT ia.MovimentacoesCreditos (UsuarioId, CompraCreditoId, TipoMovimentacao, OrigemSaldo,
                    Quantidade, SaldoAposMovimentacao)
                SELECT UsuarioId, {compra}, 'ESTORNO', 'ADICIONAL', {-quantidade}, CreditosDisponiveis
                FROM ia.SaldosCreditosAdicionais WHERE UsuarioId = {pedido.UsuarioId};
                """, ct);

        if (total == pedido.Valor)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE ia.ComprasCreditos SET StatusPagamento = 'ESTORNADO' WHERE CompraCreditoId = {compra};
                """, ct);
    }

    private async Task EstornarCicloAsync(Pedido pedido, DateTime agora, CancellationToken ct)
    {
        var ciclo = pedido.CicloAssinaturaId;
        var assinatura = pedido.AssinaturaId;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.CiclosAssinatura SET StatusCiclo = 'ESTORNADO'
            WHERE CicloAssinaturaId = {ciclo} AND AssinaturaId = {assinatura} AND StatusCiclo IN ('PAGO','ENCERRADO');
            IF @@ROWCOUNT <> 1 THROW 51013, 'Ciclo de assinatura inconsistente.', 1;
            UPDATE ia.CiclosCreditos SET StatusCiclo = 'ENCERRADO', DataEncerramento = {agora}
            WHERE UsuarioId = {pedido.UsuarioId} AND IdentificadorCiclo = {ciclo};
            UPDATE armazenamento.CiclosArmazenamento SET StatusCiclo = 'ENCERRADO'
            WHERE UsuarioId = {pedido.UsuarioId} AND IdentificadorCiclo = {ciclo.ToString()};
            """, ct);
        var fim = await db.Database.SqlQuery<DateTime?>($"""
            SELECT MAX(DataFim) AS [Value] FROM assinaturas.CiclosAssinatura
            WHERE AssinaturaId = {assinatura} AND StatusCiclo IN ('PAGO','ENCERRADO')
            """).SingleAsync(ct);
        if (fim > agora)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Assinaturas SET DataFimPeriodoAtual = {fim}, DataAlteracao = {agora}
                WHERE AssinaturaId = {assinatura} AND StatusAssinatura = 'ATIVA';
                """, ct);
            return;
        }

        var atualizadas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.Assinaturas SET StatusAssinatura = 'CANCELADA', RenovacaoAutomatica = 0,
                DataCancelamentoEfetivo = {agora}, DataFimToleranciaPagamento = NULL, DataAlteracao = {agora}
            WHERE AssinaturaId = {assinatura} AND (StatusAssinatura = 'ATIVA' OR
                (StatusAssinatura IN ('EM_ATRASO','SUSPENSA') AND DataFimToleranciaPagamento IS NOT NULL));
            """, ct);
        if (atualizadas == 1)
            await VidasSemAssinatura.InativarAsync(db, pedido.UsuarioId, agora, ct);
    }
}
