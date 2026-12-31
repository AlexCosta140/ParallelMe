using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record StatusUpgradeWeb(Guid TransacaoId, Guid AssinaturaId, Guid CicloId, Guid PlanoAnteriorId, Guid PlanoDestinoId,
    string Estado, string StatusPagamento, decimal Valor, string Moeda, DateTimeOffset CriadoEm, DateTimeOffset? ConfirmadoEm, DateTimeOffset? RevertidoEm);

public sealed partial class FluxoPagamentos
{
    private sealed record UpgradeWeb(Guid PlanoAnteriorId, decimal MensalidadeDestino, string Estado,
        long? CotaAnteriorBytes, Guid? FranquiaAnteriorId, long BonusCreditos);
    private sealed record BeneficiosUpgrade(string CodigoDestino, Guid? FranquiaAnteriorId,
        Guid? FranquiaDestinoId, long CreditosConcedidos, long CreditosDestino, long CotaAnteriorBytes, long CotaDestinoBytes,
        DateTime Inicio, DateTime Fim);

    public Task<StatusUpgradeWeb?> ObterUpgradeAsync(Guid usuario, Guid assinatura, Guid id, CancellationToken ct)
        => UpgradesConsultaveis(usuario, assinatura).Where(_ => new SegurancaVida(db).Elegiveis(usuario).Any())
            .SingleOrDefaultAsync(u => u.TransacaoId == id, ct);

    public async Task<List<StatusUpgradeWeb>?> ListarUpgradesAsync(Guid usuario, Guid assinatura, int pagina, CancellationToken ct)
    {
        var acesso = new SegurancaVida(db).Elegiveis(usuario);
        if (!await db.Assinaturas.AnyAsync(a => a.UsuarioId == usuario && a.AssinaturaId == assinatura && acesso.Any(), ct))
            return null;
        return await UpgradesConsultaveis(usuario, assinatura).Where(_ => acesso.Any())
            .OrderByDescending(u => u.CriadoEm).ThenByDescending(u => u.TransacaoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    public async Task<List<StatusUpgradeWeb>?> ListarUpgradesSemAplicacaoAsync(Guid operador, int pagina, CancellationToken ct)
    {
        var autorizado = db.Database.SqlQuery<int>($"SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({operador}, {PermissaoEstorno})");
        if (!await autorizado.AnyAsync(ct))
            return null;
        return await UpgradesConsultaveis(null, null)
            .Where(u => u.Estado == "SEM_APLICACAO" && u.StatusPagamento == "PAGA" && autorizado.Any())
            .OrderBy(u => u.ConfirmadoEm).ThenBy(u => u.TransacaoId).Skip((pagina - 1) * 30).Take(30).ToListAsync(ct);
    }

    private IQueryable<StatusUpgradeWeb> UpgradesConsultaveis(Guid? usuario, Guid? assinatura)
        => db.Database.SqlQuery<StatusUpgradeWeb>($"""
            SELECT t.TransacaoId, t.AssinaturaId, t.CicloAssinaturaId AS CicloId, u.PlanoAnteriorId,
                t.ReferenciaInternaId AS PlanoDestinoId, u.Estado, t.StatusTransacao AS StatusPagamento, t.Valor, t.Moeda,
                TODATETIMEOFFSET(t.DataCriacao, '+00:00') AS CriadoEm,
                TODATETIMEOFFSET(u.ConfirmadoEm, '+00:00') AS ConfirmadoEm,
                TODATETIMEOFFSET(u.RevertidoEm, '+00:00') AS RevertidoEm
            FROM assinaturas.UpgradesWeb u JOIN pagamentos.Transacoes t ON t.TransacaoId = u.TransacaoId
            WHERE ({usuario} IS NULL OR t.UsuarioId = {usuario}) AND ({assinatura} IS NULL OR t.AssinaturaId = {assinatura})
            """);

    public async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> CriarCheckoutUpgradeAsync(Guid usuario,
        Guid assinatura, Guid plano, decimal valorEsperado, Guid idempotencia, CancellationToken ct)
    {
        var (resultado, pedido) = await PrepararUpgradeAsync(usuario, assinatura, plano, valorEsperado, idempotencia, ct);
        return pedido is null ? (resultado, null) : await PublicarCheckoutAsync(usuario, pedido, ct);
    }

    private async Task<(ResultadoFinanceiro, Pedido?)> PrepararUpgradeAsync(Guid usuario, Guid assinatura,
        Guid plano, decimal valorEsperado, Guid idempotencia, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return (ResultadoFinanceiro.NaoEncontrado, null);

        var chave = $"{usuario:N}:{idempotencia:N}";
        var anterior = await db.Database.SqlQuery<Guid>($"""
            SELECT TransacaoId AS [Value] FROM pagamentos.Transacoes WHERE UsuarioId = {usuario} AND ChaveIdempotencia = {chave}
            """).SingleOrDefaultAsync(ct);
        if (anterior != Guid.Empty)
        {
            var pedidoExistente = await Pedidos().SingleAsync(p => p.TransacaoId == anterior, ct);
            return pedidoExistente.AssinaturaId == assinatura && pedidoExistente.ReferenciaInternaId == plano &&
                pedidoExistente.Valor == valorEsperado && await UpgradeAsync(anterior, ct) is not null
                ? (ResultadoFinanceiro.Sucesso, pedidoExistente) : (ResultadoFinanceiro.Conflito, null);
        }

        var agora = DateTimeOffset.UtcNow;
        var cotacao = await new CotacoesUpgradeWeb(db, TimeProvider.System)
            .ObterNoInstanteAsync(usuario, assinatura, plano, agora, null, ct);
        if (cotacao is null)
            return (ResultadoFinanceiro.NaoEncontrado, null);
        if (cotacao.ValorProporcional != valorEsperado)
            return (ResultadoFinanceiro.Conflito, null);

        var atual = await AssinaturaAtual(usuario, ct);
        if (atual is null || atual.AssinaturaId != assinatura)
            return (ResultadoFinanceiro.Conflito, null);
        if (await BeneficiosUpgradeAsync(usuario, cotacao.CicloId, atual.PlanoId, plano, agora.UtcDateTime, ct) is null)
            return (ResultadoFinanceiro.Conflito, null);

        var provedor = await Provedores(mercadoPago.Ambiente, true).Select(id => (Guid?)id).SingleOrDefaultAsync(ct)
            ?? throw new ParametroSistemaIndisponivelException("Checkout indisponível para novas transações.");
        var transacao = Guid.NewGuid();
        var expira = agora.AddMinutes(30) < cotacao.FimDoCiclo ? agora.AddMinutes(30) : cotacao.FimDoCiclo;
        var descricao = $"Upgrade de plano - {cotacao.Nome}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, ProvedorPagamentoId, AssinaturaId, CicloAssinaturaId,
                TipoOrigem, ReferenciaInternaId, ChaveIdempotencia, Valor, Moeda, Descricao, DataCriacao, DataExpiracao)
            VALUES ({transacao}, {usuario}, {provedor}, {assinatura}, {cotacao.CicloId}, 'ASSINATURA',
                {plano}, {chave}, {cotacao.ValorProporcional}, {cotacao.Moeda}, {descricao}, {agora.UtcDateTime}, {expira.UtcDateTime});
            INSERT assinaturas.UpgradesWeb (TransacaoId, PlanoAnteriorId, MensalidadeDestino)
            VALUES ({transacao}, {atual.PlanoId}, {cotacao.ValorMensalDestino});
            INSERT pagamentos.HistoricoTransacoes (TransacaoId, StatusNovo, Evento, DataEvento)
            VALUES ({transacao}, 'CRIADA', 'CHECKOUT_UPGRADE', {agora.UtcDateTime});
            """, ct);
        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == transacao, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, pedido);
    }

    private Task<UpgradeWeb?> UpgradeAsync(Guid id, CancellationToken ct)
        => db.Database.SqlQuery<UpgradeWeb>($"""
            SELECT PlanoAnteriorId, MensalidadeDestino, Estado, CotaAnteriorBytes, FranquiaAnteriorId, BonusCreditos
            FROM assinaturas.UpgradesWeb WHERE TransacaoId = {id}
            """).SingleOrDefaultAsync(ct);

    private async Task AplicarUpgradeAsync(Pedido pedido, UpgradeWeb upgrade, Guid destino, DateTime agora, CancellationToken ct)
    {
        var atual = await AssinaturaAtual(pedido.UsuarioId, ct);
        var cotacao = pedido.AssinaturaId is Guid assinatura
            ? await new CotacoesUpgradeWeb(db, TimeProvider.System).ObterNoInstanteAsync(pedido.UsuarioId, assinatura, destino,
                new DateTimeOffset(agora, TimeSpan.Zero), pedido.TransacaoId, ct)
            : null;

        var elegivel = cotacao is not null && atual?.PlanoId == upgrade.PlanoAnteriorId &&
            cotacao.CicloId == pedido.CicloAssinaturaId && cotacao.ValorMensalDestino == upgrade.MensalidadeDestino;
        var beneficios = elegivel && pedido.CicloAssinaturaId is Guid ciclo
            ? await BeneficiosUpgradeAsync(pedido.UsuarioId, ciclo, upgrade.PlanoAnteriorId, destino, agora, ct)
            : null;
        if (beneficios is null)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.UpgradesWeb SET Estado = 'SEM_APLICACAO', ConfirmadoEm = {agora}
                WHERE TransacaoId = {pedido.TransacaoId};
                """, ct);
            return;
        }

        var diferenca = Math.Max(0, beneficios.CreditosDestino - beneficios.CreditosConcedidos);
        var proporcao = (decimal)(beneficios.Fim - agora).Ticks / (beneficios.Fim - beneficios.Inicio).Ticks;
        var bonus = (long)Math.Floor(diferenca * proporcao);
        var chaveCiclo = pedido.CicloAssinaturaId!.Value.ToString("D");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE assinaturas.Assinaturas SET PlanoId = {destino}, DataAlteracao = {agora}
            WHERE AssinaturaId = {pedido.AssinaturaId};

            UPDATE ia.CiclosCreditos SET CodigoPlano = {beneficios.CodigoDestino}, FranquiaId = {beneficios.FranquiaDestinoId},
                CreditosConcedidos = CreditosConcedidos + {bonus}, CreditosRestantes = CreditosRestantes + {bonus}
            WHERE IdentificadorCiclo = {pedido.CicloAssinaturaId} AND UsuarioId = {pedido.UsuarioId};

            INSERT ia.MovimentacoesCreditos (UsuarioId, CicloCreditoId, TipoMovimentacao, OrigemSaldo, Quantidade,
                SaldoAposMovimentacao, Observacao)
            SELECT UsuarioId, CicloCreditoId, 'CONCESSAO', 'MENSAL', {bonus}, CreditosRestantes, N'Upgrade Web proporcional'
            FROM ia.CiclosCreditos WHERE IdentificadorCiclo = {pedido.CicloAssinaturaId} AND {bonus} > 0;

            UPDATE armazenamento.CiclosArmazenamento SET CotaPlanoBytes = {beneficios.CotaDestinoBytes}
            WHERE IdentificadorCiclo = {chaveCiclo} AND UsuarioId = {pedido.UsuarioId};

            UPDATE assinaturas.UpgradesWeb SET Estado = 'APLICADO', ConfirmadoEm = {agora}, BonusCreditos = {bonus},
                CotaAnteriorBytes = {beneficios.CotaAnteriorBytes}, FranquiaAnteriorId = {beneficios.FranquiaAnteriorId}
            WHERE TransacaoId = {pedido.TransacaoId};

            INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior, StatusNovo, PlanoAnteriorId, PlanoNovoId)
            VALUES ({pedido.AssinaturaId}, {pedido.UsuarioId}, 'UPGRADE_APLICADO', 'ATIVA', 'ATIVA', {upgrade.PlanoAnteriorId}, {destino});
            """, ct);
    }

    private Task<BeneficiosUpgrade?> BeneficiosUpgradeAsync(Guid usuario, Guid ciclo, Guid anterior, Guid destino, DateTime agora, CancellationToken ct)
    {
        var chaveCiclo = ciclo.ToString("D");
        return db.Database.SqlQuery<BeneficiosUpgrade>($"""
            SELECT p.CodigoPlano AS CodigoDestino, i.FranquiaId AS FranquiaAnteriorId,
                f.FranquiaId AS FranquiaDestinoId, i.CreditosConcedidos, COALESCE(f.QuantidadeCreditos, 0) AS CreditosDestino,
                a.CotaPlanoBytes AS CotaAnteriorBytes, c.EspacoBytes AS CotaDestinoBytes, i.DataInicio AS Inicio, i.DataFim AS Fim
            FROM ia.CiclosCreditos i
            JOIN assinaturas.Planos origem ON origem.PlanoId = {anterior} AND origem.CodigoPlano = i.CodigoPlano
            JOIN assinaturas.Planos p ON p.PlanoId = {destino}
            JOIN armazenamento.CiclosArmazenamento a ON a.UsuarioId = i.UsuarioId AND a.IdentificadorCiclo = {chaveCiclo}
                AND a.StatusCiclo = 'ATIVO' AND a.InicioCiclo <= {agora} AND a.FimCiclo > {agora}
            JOIN armazenamento.CotasPlano c ON c.CodigoPlano = p.CodigoPlano AND c.Ativa = 1 AND c.EspacoBytes >= a.CotaPlanoBytes
            OUTER APPLY (
                SELECT TOP (1) f.FranquiaId, f.QuantidadeCreditos FROM ia.FranquiasCreditosPlano f
                WHERE f.CodigoPlano = p.CodigoPlano AND f.Ativa = 1 AND f.DataInicioVigencia <= {agora}
                    AND (f.DataFimVigencia IS NULL OR f.DataFimVigencia > {agora})
                ORDER BY f.DataInicioVigencia DESC, f.DataCriacao DESC, f.FranquiaId
            ) f
            WHERE i.UsuarioId = {usuario} AND i.IdentificadorCiclo = {ciclo}
                AND i.StatusCiclo = 'ATIVO' AND i.DataInicio <= {agora} AND i.DataFim > {agora}
            """).SingleOrDefaultAsync(ct);
    }

    private Task<bool> TemUpgradeAplicadoAsync(Guid ciclo, CancellationToken ct)
        => db.Database.SqlQuery<int>($"""
            SELECT 1 AS [Value] FROM assinaturas.UpgradesWeb u JOIN pagamentos.Transacoes t ON t.TransacaoId = u.TransacaoId
            WHERE t.CicloAssinaturaId = {ciclo} AND u.Estado = 'APLICADO' AND u.RevertidoEm IS NULL
            """).AnyAsync(ct);

    private async Task ReverterUpgradeAsync(Pedido pedido, UpgradeWeb upgrade, DateTime agora, CancellationToken ct)
    {
        var ciclo = pedido.CicloAssinaturaId!.Value;
        var revertida = await db.Database.SqlQuery<int>($"""
            UPDATE assinaturas.UpgradesWeb SET RevertidoEm = {agora} WHERE TransacaoId = {pedido.TransacaoId};

            UPDATE a SET PlanoId = {upgrade.PlanoAnteriorId}, DataAlteracao = {agora}
            FROM assinaturas.Assinaturas a
            JOIN assinaturas.CiclosAssinatura f ON f.AssinaturaId = a.AssinaturaId AND f.CicloAssinaturaId = {ciclo}
            WHERE a.AssinaturaId = {pedido.AssinaturaId} AND a.UsuarioId = {pedido.UsuarioId}
                AND a.PlanoId = {pedido.ReferenciaInternaId} AND a.StatusAssinatura = 'ATIVA'
                AND f.StatusCiclo = 'PAGO' AND a.DataFimPeriodoAtual = f.DataFim AND f.DataFim > {agora}
                AND NOT EXISTS (SELECT 1 FROM assinaturas.CiclosAssinatura posterior
                    WHERE posterior.AssinaturaId = a.AssinaturaId AND posterior.NumeroCiclo > f.NumeroCiclo);
            DECLARE @alterada int = @@ROWCOUNT;

            IF @alterada = 1
            BEGIN
                DECLARE @reducoes TABLE (CicloId uniqueidentifier, Quantidade bigint, Saldo bigint);
                UPDATE i SET CodigoPlano = p.CodigoPlano, FranquiaId = {upgrade.FranquiaAnteriorId},
                    CreditosRestantes = CASE WHEN i.CreditosRestantes >= {upgrade.BonusCreditos}
                        THEN i.CreditosRestantes - {upgrade.BonusCreditos} ELSE 0 END
                OUTPUT inserted.CicloCreditoId, inserted.CreditosRestantes - deleted.CreditosRestantes, inserted.CreditosRestantes
                    INTO @reducoes
                FROM ia.CiclosCreditos i JOIN assinaturas.Planos p ON p.PlanoId = {upgrade.PlanoAnteriorId}
                WHERE i.UsuarioId = {pedido.UsuarioId} AND i.IdentificadorCiclo = {ciclo};

                INSERT ia.MovimentacoesCreditos (UsuarioId, CicloCreditoId, TipoMovimentacao, OrigemSaldo,
                    Quantidade, SaldoAposMovimentacao, Observacao)
                SELECT {pedido.UsuarioId}, CicloId, 'ESTORNO', 'MENSAL', Quantidade, Saldo, N'Estorno de upgrade Web'
                FROM @reducoes WHERE Quantidade <> 0;

                UPDATE armazenamento.CiclosArmazenamento SET CotaPlanoBytes = {upgrade.CotaAnteriorBytes}
                WHERE UsuarioId = {pedido.UsuarioId} AND IdentificadorCiclo = {ciclo.ToString("D")};

                INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior, StatusNovo,
                    PlanoAnteriorId, PlanoNovoId)
                VALUES ({pedido.AssinaturaId}, {pedido.UsuarioId}, 'UPGRADE_ESTORNADO', 'ATIVA', 'ATIVA',
                    {pedido.ReferenciaInternaId}, {upgrade.PlanoAnteriorId});
            END;
            SELECT @alterada AS [Value];
            """).ToListAsync(ct);

        if (revertida.Single() == 1)
        {
            var capacidade = await new CalculadorCapacidadeVida(db).CalcularAsync(pedido.UsuarioId, ct);
            if (capacidade is not { Disponivel: true, LimiteTotal: int limite })
                throw new ParametroSistemaIndisponivelException("Capacidade após estorno de upgrade indisponível.");
            await VidasSemAssinatura.InativarExcedentesAsync(db, pedido.UsuarioId, limite, agora, ct);
        }
    }
}
