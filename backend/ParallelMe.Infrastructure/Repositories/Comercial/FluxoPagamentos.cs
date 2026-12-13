using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed partial class FluxoPagamentos(ParallelMeDbContext db, MercadoPago mercadoPago)
{
    private sealed record Oferta(Guid Id, string Nome, decimal Valor, string Moeda, long Creditos);
    private sealed record Pedido(Guid TransacaoId, Guid UsuarioId, Guid? ProvedorPagamentoId, string TipoOrigem,
        Guid? ReferenciaInternaId, Guid? AssinaturaId, Guid? CicloAssinaturaId, string StatusTransacao,
        decimal Valor, string Moeda, string? Descricao, string? UrlCheckout, DateTime? DataExpiracao,
        string? ReferenciaExterna, Guid? AlteracaoPlanoId);
    private sealed record CicloAnterior(Guid AssinaturaId, Guid PlanoId, string? StatusAssinatura,
        DateTime? DataFimPeriodoAtual, byte? DiaCobrancaOriginal, bool CancelamentoAgendado, int Numero,
        string? ProvedorPagamento, bool RenovacaoAutomatica, DateTime? DataFimToleranciaPagamento)
    {
        public bool PodeRegularizar => StatusAssinatura == "ATIVA" ||
            (RenovacaoWeb && !CancelamentoAgendado &&
                DataFimToleranciaPagamento.HasValue && StatusAssinatura is ("EM_ATRASO" or "SUSPENSA"));
        public bool RenovacaoWeb => !RenovacaoAutomatica && ProvedorPagamento is ("MERCADO_PAGO" or "PROMOCIONAL");
    }

    private IQueryable<Pedido> Pedidos() => db.Database.SqlQueryRaw<Pedido>("""
        SELECT TransacaoId, UsuarioId, ProvedorPagamentoId, TipoOrigem, ReferenciaInternaId,
            AssinaturaId, CicloAssinaturaId, StatusTransacao, Valor, Moeda, Descricao, UrlCheckout,
            DataExpiracao, ReferenciaExterna, AlteracaoPlanoId
        FROM pagamentos.Transacoes
        """);

    private IQueryable<Guid> Provedores(string ambiente, bool vendas) => db.Database.SqlQuery<Guid>($"""
        SELECT ProvedorPagamentoId AS [Value] FROM pagamentos.Provedores WHERE Codigo = 'MERCADO_PAGO'
            AND Ambiente = {ambiente} AND Ativo = 1 AND ({vendas} = 0 OR DisponivelParaNovasTransacoes = 1)
        """);

    public Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> CriarCheckoutAsync(
        Guid usuario, CheckoutRequest dados, CancellationToken ct) => CriarCheckoutAsync(usuario, dados, null, null, ct);

    public async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> RenovarAsync(Guid usuario,
        Guid assinatura, Guid idempotencia, CancellationToken ct)
    {
        var plano = await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinatura && a.UsuarioId == usuario)
            .Select(a => (Guid?)a.PlanoId).SingleOrDefaultAsync(ct);
        return plano.HasValue
            ? await CriarCheckoutAsync(usuario, new() { Tipo = "ASSINATURA", ProdutoId = plano.Value, Idempotencia = idempotencia }, assinatura, null, ct)
            : (ResultadoFinanceiro.NaoEncontrado, null);
    }

    public async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> PagarDowngradeAsync(Guid usuario,
        Guid assinatura, Guid alteracao, Guid idempotencia, CancellationToken ct)
    {
        var solicitacao = await new DowngradesWeb(db).ObterAsync(usuario, assinatura, alteracao, ct);
        return solicitacao is null ? (ResultadoFinanceiro.NaoEncontrado, null) :
            await CriarCheckoutAsync(usuario, new() { Tipo = "ASSINATURA", ProdutoId = solicitacao.PlanoDestinoId, Idempotencia = idempotencia },
                assinatura, alteracao, ct);
    }

    private async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> CriarCheckoutAsync(
        Guid usuario, CheckoutRequest dados, Guid? renovacao, Guid? alteracao, CancellationToken ct)
    {
        var (resultado, pedido) = await PrepararCheckoutAsync(usuario, dados, renovacao, alteracao, ct);
        return pedido is null ? (resultado, null) : await PublicarCheckoutAsync(usuario, pedido, ct);
    }

    public async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> ComprarEspacoAsync(Guid usuario,
        int pacote, decimal valorEsperado, Guid idempotencia, CancellationToken ct)
    {
        var (resultado, pedido) = await PrepararCompraEspacoAsync(usuario, pacote, valorEsperado, idempotencia, ct);
        return pedido is null ? (resultado, null) : await PublicarCheckoutAsync(usuario, pedido, ct);
    }

    private async Task<(ResultadoFinanceiro Resultado, Pedido? Pedido)> PrepararCompraEspacoAsync(Guid usuario,
        int pacote, decimal valorEsperado, Guid idempotencia, CancellationToken ct)
    {
        var chave = $"{usuario:N}:{idempotencia:N}";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return (ResultadoFinanceiro.NaoEncontrado, null);

        var anterior = await db.Database.SqlQuery<Guid>($"""
            SELECT TransacaoId AS [Value] FROM pagamentos.Transacoes WHERE UsuarioId = {usuario} AND ChaveIdempotencia = {chave}
            """).SingleOrDefaultAsync(ct);
        if (anterior != Guid.Empty)
        {
            var existente = await Pedidos().SingleAsync(p => p.TransacaoId == anterior, ct);
            var compra = await new ComprasEspacoWeb(db).ObterAsync(usuario, anterior, ct);
            return compra?.PacoteId == pacote && existente.Valor == valorEsperado
                ? (ResultadoFinanceiro.Sucesso, existente) : (ResultadoFinanceiro.Conflito, null);
        }

        var agora = DateTime.UtcNow;
        var oferta = await ComprasEspacoWeb.OfertaAsync(db, usuario, pacote, agora, ct);
        if (oferta is null)
            return (ResultadoFinanceiro.NaoEncontrado, null);
        var cotacao = oferta.Cotacao(agora);
        if (cotacao.Valor != valorEsperado)
            return (ResultadoFinanceiro.Conflito, null);
        var provedor = await Provedores(mercadoPago.Ambiente, true).Select(id => (Guid?)id).SingleOrDefaultAsync(ct)
            ?? throw new ParametroSistemaIndisponivelException("Checkout indisponível para novas transações.");
        var transacao = Guid.NewGuid();
        var expira = agora.AddMinutes(30) < oferta.FimCiclo ? agora.AddMinutes(30) : oferta.FimCiclo;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, ProvedorPagamentoId, AssinaturaId, TipoOrigem,
                ChaveIdempotencia, Valor, Moeda, Descricao, DataCriacao, DataExpiracao)
            VALUES ({transacao}, {usuario}, {provedor}, {oferta.AssinaturaId}, 'ARMAZENAMENTO',
                {chave}, {cotacao.Valor}, {cotacao.Moeda}, {oferta.Nome}, {agora}, {expira});
            INSERT armazenamento.ComprasEspacoWeb (TransacaoId, PacoteEspacoId, CicloArmazenamentoId, EspacoBytes, ValidaAte)
            VALUES ({transacao}, {pacote}, {oferta.CicloId}, {oferta.EspacoBytes}, {oferta.FimCiclo});
            INSERT pagamentos.HistoricoTransacoes (TransacaoId, StatusNovo, Evento, DataEvento)
            VALUES ({transacao}, 'CRIADA', 'COMPRA_ESPACO', {agora});
            """, ct);
        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == transacao, ct);
        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, pedido);
    }

    private async Task<(ResultadoFinanceiro Resultado, CheckoutResponse? Checkout)> PublicarCheckoutAsync(
        Guid usuario, Pedido pedido, CancellationToken ct)
    {
        if (pedido.StatusTransacao == "CRIADA" && pedido.Valor > 0)
        {
            if (pedido.DataExpiracao is not DateTime expira || expira <= DateTime.UtcNow)
                return (ResultadoFinanceiro.Conflito, null);

            var url = await mercadoPago.CriarPreferenciaAsync(pedido.TransacaoId,
                pedido.Descricao ?? "ParallelMe", pedido.Valor, pedido.Moeda, expira, ct);
            // Em chamadas simultâneas, apenas a preferência persistida é entregue ao usuário.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE pagamentos.Transacoes SET UrlCheckout = {url}, StatusTransacao = 'AGUARDANDO_PAGAMENTO',
                    DataAlteracao = SYSUTCDATETIME()
                WHERE TransacaoId = {pedido.TransacaoId} AND UsuarioId = {usuario} AND StatusTransacao = 'CRIADA';
                """, ct);
            pedido = await Pedidos().SingleAsync(p => p.TransacaoId == pedido.TransacaoId && p.UsuarioId == usuario, ct);
        }

        return (ResultadoFinanceiro.Sucesso, new(pedido.TransacaoId, pedido.StatusTransacao, pedido.Valor, pedido.Moeda,
            pedido.StatusTransacao == "AGUARDANDO_PAGAMENTO" && pedido.DataExpiracao > DateTime.UtcNow ? pedido.UrlCheckout : null,
            pedido.DataExpiracao.HasValue ? DateTime.SpecifyKind(pedido.DataExpiracao.Value, DateTimeKind.Utc) : null));
    }

    private async Task<(ResultadoFinanceiro Resultado, Pedido? Pedido)> PrepararCheckoutAsync(
        Guid usuario, CheckoutRequest dados, Guid? renovacao, Guid? alteracao, CancellationToken ct, ConfirmacaoAdicionaisRenovacao? adicionais = null)
    {
        var chave = $"{usuario:N}:{dados.Idempotencia:N}";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await new SegurancaVida(db).BloquearUsuario(usuario, ct))
            return (ResultadoFinanceiro.NaoEncontrado, null);
        var anterior = await db.Database.SqlQuery<Guid>($"""
            SELECT TransacaoId AS [Value] FROM pagamentos.Transacoes WHERE UsuarioId = {usuario} AND ChaveIdempotencia = {chave}
            """).SingleOrDefaultAsync(ct);
        if (anterior != Guid.Empty)
        {
            var existente = await Pedidos().SingleAsync(p => p.TransacaoId == anterior && p.UsuarioId == usuario, ct);
            return existente.TipoOrigem == dados.Tipo && existente.ReferenciaInternaId == dados.ProdutoId &&
                (renovacao is null || existente.AssinaturaId == renovacao) && existente.AlteracaoPlanoId == alteracao &&
                await UpgradeAsync(anterior, ct) is null && await MesmaSelecaoAdicionaisAsync(existente, adicionais, ct)
                ? (ResultadoFinanceiro.Sucesso, existente) : (ResultadoFinanceiro.Conflito, null);
        }

        Oferta? oferta;
        Guid? assinaturaId = null;
        if (dados.Tipo == "ASSINATURA")
        {
            oferta = await db.Database.SqlQuery<Oferta>($"""
                SELECT PlanoId AS Id, Nome, ValorMensal AS Valor, Moeda, CAST(0 AS bigint) AS Creditos
                FROM assinaturas.Planos WHERE PlanoId = {dados.ProdutoId} AND Ativo = 1
                    AND DisponivelParaVenda = 1 AND ValorMensal IS NOT NULL
                """).SingleOrDefaultAsync(ct);
            var atual = await AssinaturaAtual(usuario, ct);
            assinaturaId = atual?.AssinaturaId;
            if (renovacao.HasValue && (atual is null || atual.AssinaturaId != renovacao || !atual.RenovacaoWeb))
                return (ResultadoFinanceiro.Conflito, null);
            if (atual is not null && (atual.CancelamentoAgendado || !atual.PodeRegularizar))
                return (ResultadoFinanceiro.Conflito, null);
            if (alteracao is Guid mudanca)
            {
                var downgrade = await DowngradesWeb.Solicitacoes(db).SingleOrDefaultAsync(d => d.Id == mudanca, ct);
                if (!DowngradeAplicavel(atual, downgrade, dados.ProdutoId, DateTime.UtcNow) || oferta is null ||
                    !await DowngradesWeb.CatalogoValidoAsync(db, downgrade!.PlanoAtualId, downgrade.PlanoDestinoId, oferta.Valor, ct))
                    return (ResultadoFinanceiro.Conflito, null);
            }
            else if (atual is not null && (atual.PlanoId != dados.ProdutoId ||
                await DowngradesWeb.PendenteAsync(db, atual.AssinaturaId, ct)))
                return (ResultadoFinanceiro.Conflito, null);
            if (atual is not null && await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM pagamentos.Reembolsos r
                JOIN pagamentos.Transacoes t ON t.TransacaoId = r.TransacaoId
                WHERE t.AssinaturaId = {atual.AssinaturaId} AND r.StatusReembolso IN ('SOLICITADO','PROCESSANDO')
                """).AnyAsync(ct))
                return (ResultadoFinanceiro.Conflito, null);
            var agoraFiltro = DateTime.UtcNow;
            if (await Pedidos().AnyAsync(p => p.UsuarioId == usuario && p.TipoOrigem == "ASSINATURA" &&
                (p.StatusTransacao == "CRIADA" || p.StatusTransacao == "AGUARDANDO_PAGAMENTO") &&
                p.DataExpiracao > agoraFiltro, ct))
                return (ResultadoFinanceiro.Conflito, null);
        }
        else
        {
            oferta = await db.Database.SqlQuery<Oferta>($"""
                SELECT PacoteCreditoId AS Id, Nome, Valor, Moeda, QuantidadeCreditos AS Creditos
                FROM ia.PacotesCreditos WHERE PacoteCreditoId = {dados.ProdutoId} AND Ativo = 1 AND Valor > 0
                """).SingleOrDefaultAsync(ct);
        }

        if (oferta is null || oferta.Moeda != "BRL")
            return (ResultadoFinanceiro.NaoEncontrado, null);
        CotacaoRenovacaoAdicionais? cotacaoAdicionais = null;
        if (adicionais is not null && renovacao is Guid assinatura)
        {
            cotacaoAdicionais = await new SelecaoAdicionaisRenovacao(db).ParaCheckoutAsync(usuario, assinatura, adicionais, ct);
            if (cotacaoAdicionais is null || cotacaoAdicionais.PlanoId != oferta.Id ||
                cotacaoAdicionais.ValorPlano != oferta.Valor || cotacaoAdicionais.Total > 9999999999.99m)
                return (ResultadoFinanceiro.Conflito, null);
            oferta = oferta with { Valor = cotacaoAdicionais.Total, Nome = "ParallelMe - renovação com adicionais" };
        }
        Guid? provedor = null;
        if (oferta.Valor > 0)
        {
            provedor = await Provedores(mercadoPago.Ambiente, true).Select(id => (Guid?)id).SingleOrDefaultAsync(ct);
            if (provedor is null)
                throw new ParametroSistemaIndisponivelException("Checkout indisponível para novas transações.");
        }

        var id = Guid.NewGuid();
        var agora = DateTime.UtcNow;
        var expira = agora.AddMinutes(30);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.Transacoes (TransacaoId, UsuarioId, ProvedorPagamentoId, AssinaturaId, TipoOrigem,
                ReferenciaInternaId, ChaveIdempotencia, Valor, Moeda, Descricao, DataCriacao, DataExpiracao, AlteracaoPlanoId)
            VALUES ({id}, {usuario}, {provedor}, {assinaturaId}, {dados.Tipo}, {oferta.Id}, {chave}, {oferta.Valor},
                {oferta.Moeda}, {oferta.Nome}, {agora}, {expira}, {alteracao});
            """, ct);

        if (cotacaoAdicionais is not null && adicionais is not null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT assinaturas.AdicionaisPagosRenovacao (TransacaoId, Vagas, PacoteEspacoId, EspacoBytes,
                    ValorPlano, ValorVagas, ValorEspaco, VersaoSelecao)
                VALUES ({id}, {cotacaoAdicionais.Vagas}, {cotacaoAdicionais.PacoteEspacoId}, {cotacaoAdicionais.EspacoBytes},
                    {cotacaoAdicionais.ValorPlano}, {cotacaoAdicionais.ValorVagas}, {cotacaoAdicionais.ValorEspaco}, {adicionais.Versao});
                """, ct);

        if (dados.Tipo == "CREDITOS")
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.ComprasCreditos (CompraCreditoId, UsuarioId, PacoteCreditoId, QuantidadeCreditos,
                    ValorCobrado, Moeda, ProvedorPagamento)
                VALUES ({id}, {usuario}, {oferta.Id}, {oferta.Creditos}, {oferta.Valor}, {oferta.Moeda}, 'MERCADO_PAGO');
                """, ct);
        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == id, ct);

        if (oferta.Valor == 0)
        {
            var atual = await AssinaturaAtual(usuario, ct);
            if (atual?.DataFimPeriodoAtual > agora)
                return (ResultadoFinanceiro.Conflito, null);

            await AplicarPagamentoAsync(pedido, null, agora, ct);
            pedido = pedido with { StatusTransacao = "PAGA" };
        }

        await tx.CommitAsync(ct);
        return (ResultadoFinanceiro.Sucesso, pedido);
    }

    public async Task<bool> ProcessarNotificacaoAsync(long id, string requestId, string assinatura, CancellationToken ct)
    {
        if (!mercadoPago.ValidarNotificacao(id, requestId, assinatura))
            return false;

        var pagamento = await mercadoPago.ConsultarAsync(id, ct);
        if (pagamento.Status is not ("approved" or "refunded") || pagamento.TransacaoId == Guid.Empty)
            return true;

        var provedor = await Provedores(mercadoPago.Ambiente, false).SingleOrDefaultAsync(ct);
        var referencia = id.ToString(CultureInfo.InvariantCulture);
        var original = await Pedidos().SingleOrDefaultAsync(p => p.TransacaoId == pagamento.TransacaoId &&
            p.ProvedorPagamentoId == provedor, ct);
        if (original is null)
            return true;

        await RegistrarNotificacaoAsync(original, pagamento, provedor, referencia, requestId, ct);
        await ConciliarEstornosPendentesAsync(original.TransacaoId, pagamento.Id, ct);
        return true;
    }

    private async Task RegistrarNotificacaoAsync(Pedido original, PagamentoMercadoPago pagamento,
        Guid provedor, string referencia, string requestId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await BloquearContaPagamentoAsync(original.UsuarioId, ct);
        var pedido = await Pedidos().SingleAsync(p => p.TransacaoId == original.TransacaoId, ct);
        if (pedido.Valor != pagamento.Valor || pedido.Moeda != pagamento.Moeda ||
            (pedido.ReferenciaExterna is not null && pedido.ReferenciaExterna != referencia))
            throw new ParametroSistemaIndisponivelException("Confirmação de pagamento exige conciliação.");

        if (pagamento.Status == "approved" && pedido.StatusTransacao is ("CRIADA" or "AGUARDANDO_PAGAMENTO"))
            await AplicarPagamentoAsync(pedido, referencia, DateTime.UtcNow, ct);

        var payload = System.Text.Json.JsonSerializer.Serialize(new { pagamento.Id, pagamento.Valor, pagamento.Moeda });
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT pagamentos.Webhooks (ProvedorPagamentoId, TransacaoId, IdentificadorEvento, TipoEvento,
                AssinaturaValidada, StatusProcessamento, QuantidadeTentativas, PayloadJson, DataProcessamento)
            SELECT {provedor}, {pedido.TransacaoId}, {requestId}, 'payment', 1, 'PROCESSADO', 1, {payload}, SYSUTCDATETIME()
            WHERE NOT EXISTS (SELECT 1 FROM pagamentos.Webhooks WITH (UPDLOCK, HOLDLOCK)
                WHERE ProvedorPagamentoId = {provedor} AND IdentificadorEvento = {requestId});
            """, ct);
        await tx.CommitAsync(ct);
    }

    private async Task BloquearContaPagamentoAsync(Guid usuario, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @usuario uniqueidentifier;
            SELECT @usuario = UsuarioId FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {usuario};
            IF @usuario IS NULL THROW 51010, 'Conta de pagamento indisponível.', 1;
            """, ct);
    }

    private Task<CicloAnterior?> AssinaturaAtual(Guid usuario, CancellationToken ct) =>
        db.Database.SqlQuery<CicloAnterior>($"""
            SELECT a.AssinaturaId, a.PlanoId, a.StatusAssinatura, a.DataFimPeriodoAtual,
                a.DiaCobrancaOriginal, a.CancelamentoAgendado,
                COALESCE((SELECT MAX(c.NumeroCiclo) FROM assinaturas.CiclosAssinatura c
                          WHERE c.AssinaturaId = a.AssinaturaId), 0) AS Numero,
                a.ProvedorPagamento, a.RenovacaoAutomatica, a.DataFimToleranciaPagamento
            FROM assinaturas.Assinaturas a
            WHERE a.UsuarioId = {usuario} AND a.StatusAssinatura IN ('PENDENTE','ATIVA','EM_ATRASO','SUSPENSA')
            """).SingleOrDefaultAsync(ct);

    private async Task AplicarPagamentoAsync(Pedido pedido, string? referencia, DateTime agora, CancellationToken ct)
    {
        if (pedido.TipoOrigem == "CREDITOS")
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @creditos bigint;
                SELECT @creditos = QuantidadeCreditos FROM ia.ComprasCreditos WHERE CompraCreditoId = {pedido.TransacaoId}
                    AND UsuarioId = {pedido.UsuarioId} AND StatusPagamento = 'PENDENTE';
                IF @creditos IS NULL THROW 51011, 'Compra de créditos inconsistente.', 1;

                UPDATE ia.ComprasCreditos SET StatusPagamento = 'CONFIRMADO', DataConfirmacao = {agora},
                    ReferenciaPagamento = {referencia} WHERE CompraCreditoId = {pedido.TransacaoId};
                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = CreditosDisponiveis + @creditos,
                    DataAlteracao = {agora} WHERE UsuarioId = {pedido.UsuarioId};
                IF @@ROWCOUNT = 0 INSERT ia.SaldosCreditosAdicionais (UsuarioId, CreditosDisponiveis)
                    VALUES ({pedido.UsuarioId}, @creditos);
                INSERT ia.MovimentacoesCreditos (UsuarioId, CompraCreditoId, TipoMovimentacao, OrigemSaldo,
                    Quantidade, SaldoAposMovimentacao)
                SELECT UsuarioId, {pedido.TransacaoId}, 'COMPRA', 'ADICIONAL', @creditos, CreditosDisponiveis
                    FROM ia.SaldosCreditosAdicionais WHERE UsuarioId = {pedido.UsuarioId};
                """, ct);
        }
        else if (pedido.TipoOrigem == "VIDA_ADICIONAL")
        {
            await ComprasVagasWeb.ConcederAsync(db, pedido.UsuarioId, pedido.TransacaoId, agora, ct);
            await ConciliacaoAdicionais.RegistrarSeSemBeneficioAsync(db, pedido.TransacaoId, ct);
        }
        else if (pedido.TipoOrigem == "ARMAZENAMENTO")
        {
            await ComprasEspacoWeb.ConcederAsync(db, pedido.UsuarioId, pedido.TransacaoId, agora, ct);
            await ConciliacaoAdicionais.RegistrarSeSemBeneficioAsync(db, pedido.TransacaoId, ct);
        }
        else if (pedido.TipoOrigem == "ASSINATURA" && pedido.ReferenciaInternaId is Guid plano)
        {
            var upgrade = await UpgradeAsync(pedido.TransacaoId, ct);
            if (upgrade is null)
                await AplicarAssinaturaAsync(pedido, plano, referencia, agora, ct);
            else
                await AplicarUpgradeAsync(pedido, upgrade, plano, agora, ct);
        }
        else
        {
            throw new ParametroSistemaIndisponivelException("Origem de cobrança incompatível.");
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE pagamentos.Transacoes SET StatusTransacao = 'PAGA', ReferenciaExterna = {referencia},
                DataConfirmacao = {agora}, DataAlteracao = {agora}, UrlCheckout = NULL
            WHERE TransacaoId = {pedido.TransacaoId};

            INSERT pagamentos.HistoricoTransacoes (TransacaoId, StatusAnterior, StatusNovo, Evento, DataEvento)
            VALUES ({pedido.TransacaoId}, {pedido.StatusTransacao}, 'PAGA', 'CONFIRMACAO', {agora});
            """, ct);
    }

    private async Task AplicarAssinaturaAsync(Pedido pedido, Guid plano, string? referencia, DateTime agora, CancellationToken ct)
    {
        var atual = await AssinaturaAtual(pedido.UsuarioId, ct);
        if (pedido.AlteracaoPlanoId is Guid mudanca)
        {
            var downgrade = await DowngradesWeb.Solicitacoes(db).SingleOrDefaultAsync(d => d.Id == mudanca, ct);
            if (!DowngradeAplicavel(atual, downgrade, plano, agora) || atual?.AssinaturaId != pedido.AssinaturaId)
                throw new ParametroSistemaIndisponivelException("O pagamento da mudança de plano exige conciliação.");
        }
        else if (atual is not null && (atual.PlanoId != plano || !atual.PodeRegularizar ||
            await DowngradesWeb.PendenteAsync(db, atual.AssinaturaId, ct)))
            throw new ParametroSistemaIndisponivelException("A ativação da assinatura exige conciliação.");

        var manterCancelamento = atual?.CancelamentoAgendado == true ||
            (atual is null && pedido.AssinaturaId is Guid origem && await db.Assinaturas.AnyAsync(a =>
                a.AssinaturaId == origem && a.UsuarioId == pedido.UsuarioId && a.StatusAssinatura == "CANCELADA" &&
                a.DataSolicitacaoCancelamento != null, ct));

        var assinatura = atual?.AssinaturaId ?? Guid.NewGuid();
        var ciclo = Guid.NewGuid();
        var inicio = atual?.DataFimPeriodoAtual is DateTime fimAnterior && fimAnterior > agora ? fimAnterior : agora;
        var dia = atual?.DiaCobrancaOriginal ?? (byte)inicio.Day;
        var fim = VencimentoMensal(inicio, dia);
        DateTime? cancelamentoEfetivo = manterCancelamento ? fim : null;
        var numero = (atual?.Numero ?? 0) + 1;
        var uid = pedido.UsuarioId;
        var nomeProvedor = referencia is null ? "PROMOCIONAL" : "MERCADO_PAGO";
        var evento = pedido.AlteracaoPlanoId.HasValue ? "DOWNGRADE_APLICADO" : atual switch
        {
            null => "CONTRATACAO",
            { StatusAssinatura: "EM_ATRASO" or "SUSPENSA" } => "REGULARIZACAO_RENOVACAO",
            _ => "RENOVACAO"
        };
        var inicioVigencia = atual?.DataFimPeriodoAtual > agora ? (DateTime?)null : inicio;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            IF NOT EXISTS (SELECT 1 FROM assinaturas.Assinaturas WHERE AssinaturaId = {assinatura})
                INSERT assinaturas.Assinaturas (AssinaturaId, UsuarioId, PlanoId, StatusAssinatura, DataContratacao,
                    DataInicioVigencia, DataFimPeriodoAtual, DiaCobrancaOriginal, RenovacaoAutomatica, ProvedorPagamento,
                    CancelamentoAgendado, DataSolicitacaoCancelamento, DataCancelamentoEfetivo)
                VALUES ({assinatura}, {uid}, {plano}, 'ATIVA', {agora}, {inicio}, {fim}, {dia}, 0, {nomeProvedor},
                    {manterCancelamento}, CASE WHEN {manterCancelamento} = 1 THEN {agora} ELSE NULL END, {cancelamentoEfetivo});
            ELSE
                UPDATE assinaturas.Assinaturas SET DataFimPeriodoAtual = {fim}, DiaCobrancaOriginal = {dia},
                    DataInicioVigencia = COALESCE({inicioVigencia}, DataInicioVigencia), DataAlteracao = {agora},
                    DataCancelamentoEfetivo = {cancelamentoEfetivo}, DataFimToleranciaPagamento = NULL,
                    StatusAssinatura = 'ATIVA', ProvedorPagamento = {nomeProvedor}, PlanoId = {plano}
                WHERE AssinaturaId = {assinatura};

            INSERT assinaturas.CiclosAssinatura (CicloAssinaturaId, AssinaturaId, IdentificadorCiclo, PlanoId,
                NumeroCiclo, DataInicio, DataFim, ValorCobrado, Moeda, StatusCiclo, ProvedorPagamento, ReferenciaPagamento, DataPagamento)
            VALUES ({ciclo}, {assinatura}, {ciclo}, {plano}, {numero}, {inicio}, {fim}, {pedido.Valor}, {pedido.Moeda},
                'PAGO', {nomeProvedor}, {referencia}, {agora});

            INSERT assinaturas.HistoricoAssinaturas (AssinaturaId, UsuarioId, TipoEvento, StatusAnterior, StatusNovo, PlanoAnteriorId, PlanoNovoId)
            VALUES ({assinatura}, {uid}, {evento}, {atual?.StatusAssinatura}, 'ATIVA', {atual?.PlanoId}, {plano});

            UPDATE pagamentos.Transacoes SET AssinaturaId = {assinatura}, CicloAssinaturaId = {ciclo}
            WHERE TransacaoId = {pedido.TransacaoId};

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
                    WHERE r.TransacaoId = {pedido.TransacaoId}), 0) +
                COALESCE((SELECT SUM(pac.EspacoBytes)
                          FROM armazenamento.AssinaturasEspaco ae
                          JOIN armazenamento.PacotesEspaco pac ON pac.PacoteEspacoId = ae.PacoteEspacoId
                          WHERE ae.UsuarioId = {uid} AND ae.StatusAssinatura IN ('ATIVA','CANCELAMENTO_AGENDADO')
                              AND ae.DataInicio <= {inicio} AND (ae.DataFimPeriodo IS NULL OR ae.DataFimPeriodo > {inicio})), 0),
                COALESCE((SELECT SUM(TamanhoBytes) FROM armazenamento.Arquivos
                          WHERE UsuarioProprietarioId = {uid} AND StatusArquivo IN ('ATIVO','NA_LIXEIRA')), 0)
            FROM armazenamento.CotasPlano c JOIN assinaturas.Planos p ON p.CodigoPlano = c.CodigoPlano
            WHERE p.PlanoId = {plano} AND c.Ativa = 1;
            IF @@ROWCOUNT <> 1 AND EXISTS (SELECT 1 FROM assinaturas.AdicionaisPagosRenovacao
                WHERE TransacaoId = {pedido.TransacaoId} AND EspacoBytes > 0)
                THROW 51049, 'Cota de armazenamento da renovação exige conciliação.', 1;
            """, ct);

        if (pedido.AlteracaoPlanoId is Guid id)
        {
            await EncerramentoCiclosAssinatura.AplicarAsync(db, assinatura, uid, agora, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.AlteracoesAgendadas SET StatusAlteracao = 'APLICADA', DataAplicacao = {agora}
                WHERE AlteracaoAgendadaId = {id};
                """, ct);
            var capacidade = await new CalculadorCapacidadeVida(db).CalcularAsync(uid, ct);
            if (!capacidade.Disponivel || capacidade.LimiteTotal is not int limite)
                throw new ParametroSistemaIndisponivelException("Capacidade após mudança de plano indisponível.");
            await VidasSemAssinatura.InativarExcedentesAsync(db, uid, limite, agora, ct);
        }
    }

    private static bool DowngradeAplicavel(CicloAnterior? atual, DowngradeWeb? mudanca, Guid plano, DateTime agora)
        => mudanca is { Status: "AGENDADA" } && atual is { RenovacaoWeb: true, PodeRegularizar: true, CancelamentoAgendado: false } &&
            mudanca.AssinaturaId == atual.AssinaturaId && mudanca.PlanoAtualId == atual.PlanoId && mudanca.PlanoDestinoId == plano &&
            atual.DataFimPeriodoAtual == mudanca.AplicarEm.UtcDateTime && mudanca.AplicarEm.UtcDateTime <= agora;

    internal static DateTime VencimentoMensal(DateTime inicio, int diaOriginal)
    {
        var mes = inicio.AddMonths(1);
        return mes.AddDays(Math.Min(diaOriginal, DateTime.DaysInMonth(mes.Year, mes.Month)) - mes.Day);
    }
}
