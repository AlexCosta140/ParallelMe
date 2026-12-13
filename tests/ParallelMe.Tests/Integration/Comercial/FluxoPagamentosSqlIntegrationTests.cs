using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Domain.Entities.Vidas;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Domain.Entities.Seguranca;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class FluxoPagamentosSqlIntegrationTests
{
    private const string ChaveWebhook = "chave-exclusiva-de-teste-sql";
    private const long PagamentoPlano = 12001;
    private const long PagamentoPacote = 12002;

    private sealed class RelogioRenovacao(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
        public void AvancarDias(int dias) => agora = agora.AddDays(dias);
    }

    private sealed record ProvedorTeste(Guid ProvedorPagamentoId, bool Ativo, bool DisponivelParaNovasTransacoes);

    [Fact]
    public async Task CheckoutConfirmaPlanoECreditosEAplicaEstornosIdempotentes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MercadoPago:Ambiente"] = "TESTE",
            ["MercadoPago:AccessToken"] = "credencial-ficticia",
            ["MercadoPago:ChaveWebhook"] = ChaveWebhook,
            ["MercadoPago:VendedorId"] = "77",
            ["MercadoPago:UrlRetorno"] = "https://parallelme.example/retorno",
            ["MercadoPago:UrlWebhook"] = "https://parallelme.example/api/pagamentos/mercado-pago/webhook"
        }).Build();
        var remoto = new MercadoPagoSimulado();
        using var http = new HttpClient(remoto);
        var fluxo = new FluxoPagamentos(db, new MercadoPago(http, config));
        var catalogo = new ConsultasComerciais(db);
        var email = $"checkout-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("CheckoutTeste123!abc");
        var agora = DateTime.UtcNow;
        var conta = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        conta.ConfirmarEmail();
        var usuario = conta.UsuarioId;
        var pacote = Guid.NewGuid();
        var codigoPacoteEspaco = Guid.NewGuid().ToString("N");
        var operador = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        var provedorIa = Guid.NewGuid();
        var modeloIa = Guid.NewGuid();
        var anterior = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "C");
        var planoMenor = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "B");
        var vidas = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var provedor = await db.Database.SqlQueryRaw<ProvedorTeste>("""
            SELECT ProvedorPagamentoId, Ativo, DisponivelParaNovasTransacoes FROM pagamentos.Provedores
            WHERE Codigo = 'MERCADO_PAGO' AND Ambiente = 'TESTE'
            """).SingleAsync();

        try
        {
            db.Usuarios.Add(conta);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE pagamentos.Provedores SET Ativo = 1, DisponivelParaNovasTransacoes = 1
                WHERE ProvedorPagamentoId = {provedor.ProvedorPagamentoId};
                UPDATE assinaturas.Planos SET Ativo = 1, DisponivelParaVenda = 1, ValorMensal = 25.00
                WHERE PlanoId = {anterior.PlanoId};
                INSERT ia.PacotesCreditos (PacoteCreditoId, Nome, QuantidadeCreditos, Valor)
                VALUES ({pacote}, N'Pacote teste', 100, 10.00);
                """);

            var dadosPlano = new CheckoutRequest { Tipo = "ASSINATURA", ProdutoId = anterior.PlanoId, Idempotencia = Guid.NewGuid() };
            var compraPlano = await fluxo.CriarCheckoutAsync(usuario, dadosPlano, default);
            Assert.Equal(ResultadoFinanceiro.Sucesso, compraPlano.Resultado);
            Assert.Equal("AGUARDANDO_PAGAMENTO", compraPlano.Checkout!.Status);
            Assert.Equal(compraPlano.Checkout.TransacaoId, (await fluxo.CriarCheckoutAsync(usuario, dadosPlano, default)).Checkout!.TransacaoId);
            Assert.Single(remoto.Preferencias);
            Assert.Null(await catalogo.AssinaturaAsync(usuario, default));
            remoto.Pagamentos[PagamentoPlano] = (compraPlano.Checkout.TransacaoId, 25m);
            Assert.False(await fluxo.ProcessarNotificacaoAsync(PagamentoPlano, "plano", "invalida", default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(PagamentoPlano, "plano", Assinar(PagamentoPlano, "plano"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(PagamentoPlano, "plano", Assinar(PagamentoPlano, "plano"), default));
            Assert.Equal("ATIVA", (await catalogo.AssinaturaAsync(usuario, default))?.Status);
            Assert.Equal("PAGA", (await catalogo.PagamentoAsync(usuario, compraPlano.Checkout.TransacaoId, default))?.StatusTransacao);

            var compra = await fluxo.CriarCheckoutAsync(usuario, new() { Tipo = "CREDITOS", ProdutoId = pacote, Idempotencia = Guid.NewGuid() }, default);
            var transacao = compra.Checkout!.TransacaoId;
            remoto.Pagamentos[PagamentoPacote] = (transacao, 10m);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(PagamentoPacote, "creditos-1", Assinar(PagamentoPacote, "creditos-1"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(PagamentoPacote, "creditos-2", Assinar(PagamentoPacote, "creditos-2"), default));
            Assert.Equal(100, (await catalogo.SaldoCreditosAsync(usuario, default)).CreditosAdicionais);
            Assert.Equal(ResultadoFinanceiro.Proibido,
                (await fluxo.EstornarAsync(usuario, transacao, new() { Valor = 10, Idempotencia = Guid.NewGuid() }, default)).Resultado);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({operador}, {usuario});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Financeiro teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({operador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'FINANCEIRO.ESTORNAR';

                UPDATE ia.SaldosCreditosAdicionais SET CreditosDisponiveis = 20 WHERE UsuarioId = {usuario};
                """);

            var dadosEstorno = new EstornoRequest { Valor = 4m, Idempotencia = Guid.NewGuid() };
            remoto.Pendente = true;
            var estorno = await fluxo.EstornarAsync(usuario, transacao, dadosEstorno, default);
            Assert.Equal("PROCESSANDO", estorno.Estorno?.Status);
            Assert.Equal(20, (await catalogo.SaldoCreditosAsync(usuario, default)).CreditosAdicionais);
            remoto.Pendente = false;
            Assert.True(await fluxo.ProcessarNotificacaoAsync(PagamentoPacote, "estorno", Assinar(PagamentoPacote, "estorno"), default));
            Assert.Equal(estorno.Estorno?.ReembolsoId,
                (await fluxo.EstornarAsync(usuario, transacao, dadosEstorno, default)).Estorno?.ReembolsoId);
            Assert.Equal(-20, (await catalogo.SaldoCreditosAsync(usuario, default)).CreditosAdicionais);
            var ciclo = (await catalogo.SaldoCreditosAsync(usuario, default)).CicloCreditoId!.Value;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Provedores (ProvedorId, Codigo, Nome) VALUES ({provedorIa}, {provedorIa.ToString("N")}, N'Teste');
                INSERT ia.Modelos (ModeloId, ProvedorId, CodigoModelo, NomeExibicao)
                VALUES ({modeloIa}, {provedorIa}, N'teste', N'Teste');
                UPDATE ia.CiclosCreditos SET CreditosConcedidos = 50, CreditosRestantes = 50 WHERE CicloCreditoId = {ciclo};
                """);
            var funcao = await db.Database.SqlQueryRaw<Guid>("SELECT TOP (1) FuncaoId AS [Value] FROM ia.Funcoes").FirstAsync();
            var erroSaldo = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
                EXEC ia.usp_ReservarCreditos @OperacaoId={Guid.NewGuid()}, @UsuarioId={usuario},
                    @CicloCreditoId={ciclo}, @FuncaoId={funcao}, @ModeloId={modeloIa}, @VersaoConfiguracao=1, @CreditosReservados=1
                """));
            Assert.Equal(50015, erroSaldo.Number);

            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await fluxo.EstornarAsync(usuario, transacao, new() { Valor = 7m, Idempotencia = Guid.NewGuid() }, default)).Resultado);
            Assert.Equal("CONCLUIDO",
                (await fluxo.EstornarAsync(usuario, transacao, new() { Valor = 6m, Idempotencia = Guid.NewGuid() }, default)).Estorno?.Status);
            Assert.Equal(-80, (await catalogo.SaldoCreditosAsync(usuario, default)).CreditosAdicionais);
            Assert.Equal("ESTORNADA", (await catalogo.PagamentoAsync(usuario, transacao, default))?.StatusTransacao);

            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, compraPlano.Checkout.TransacaoId,
                new() { Valor = 25m, Idempotencia = Guid.NewGuid() }, default)).Estorno?.Status);
            Assert.Null(await catalogo.AssinaturaAsync(usuario, default));
            Assert.Equal(3, remoto.Estornos.Count);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('COMERCIAL.CONSULTAR_RENOVACOES','COMERCIAL.GERIR_TOLERANCIA');
                """);
            var relogio = new RelogioRenovacao(DateTimeOffset.UtcNow);
            var renovacoes = new RenovacoesAssinatura(db, relogio);
            var politica = (await renovacoes.PoliticaAsync(usuario, default)).Dados!;
            Assert.Equal(0, politica.ToleranciaDias);
            Assert.Equal(ResultadoFinanceiro.Sucesso, (await renovacoes.AtualizarPoliticaAsync(usuario, 3,
                politica.VersaoRegistro, "Validação de tolerância Web", default)).Resultado);
            Assert.Equal(ResultadoFinanceiro.Conflito, (await renovacoes.AtualizarPoliticaAsync(usuario, 1,
                politica.VersaoRegistro, "Versão anterior de teste", default)).Resultado);

            var novaCompra = await fluxo.CriarCheckoutAsync(usuario,
                new() { Tipo = "ASSINATURA", ProdutoId = anterior.PlanoId, Idempotencia = Guid.NewGuid() }, default);
            remoto.Pagamentos[12003] = (novaCompra.Checkout!.TransacaoId, 25m);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12003, "nova", Assinar(12003, "nova"), default));
            var assinatura = await db.Assinaturas.AsNoTracking().SingleAsync(a => a.UsuarioId == usuario && a.StatusAssinatura == "ATIVA");
            var assinaturaId = assinatura.AssinaturaId;
            var fim = relogio.GetUtcNow().UtcDateTime.AddMinutes(-1);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Assinaturas SET DataInicioVigencia = {fim.AddMonths(-1)}, DataFimPeriodoAtual = {fim}
                WHERE AssinaturaId = {assinaturaId};
                UPDATE assinaturas.CiclosAssinatura SET DataInicio = {fim.AddMonths(-1)}, DataFim = {fim}
                WHERE AssinaturaId = {assinaturaId};
                UPDATE c SET InicioCiclo = {fim.AddMonths(-1)}, FimCiclo = {fim}
                FROM armazenamento.CiclosArmazenamento c JOIN assinaturas.CiclosAssinatura f
                    ON f.IdentificadorCiclo = TRY_CONVERT(uniqueidentifier, c.IdentificadorCiclo)
                WHERE f.AssinaturaId = {assinaturaId};
                UPDATE c SET DataInicio = {fim.AddMonths(-1)}, DataFim = {fim}
                FROM ia.CiclosCreditos c JOIN assinaturas.CiclosAssinatura f ON f.IdentificadorCiclo = c.IdentificadorCiclo
                WHERE f.AssinaturaId = {assinaturaId};
                """);
            var worker = new CancelamentoAssinatura(db, relogio);
            var pendente = Assert.Single(await worker.ListarVencidasAsync(default), a => a.AssinaturaId == assinaturaId);
            Assert.True(await worker.EncerrarAsync(pendente, default));
            Assert.False(await worker.EncerrarAsync(pendente, default));
            var atraso = (await renovacoes.SituacaoAsync(usuario, assinaturaId, default))!;
            Assert.Equal("EM_ATRASO", atraso.Status);
            Assert.Equal(fim.AddDays(3), atraso.FimTolerancia.GetValueOrDefault(), TimeSpan.FromMilliseconds(1));
            Assert.True(atraso.CheckoutDisponivel);
            Assert.Contains((await renovacoes.CasosAsync(usuario, "EM_ATRASO", 1, default)).Dados!, c => c.AssinaturaId == assinaturaId);
            Assert.True((await renovacoes.TotaisAsync(usuario, default)).Dados!.EmAtraso >= 1);
            Assert.Null(await renovacoes.SituacaoAsync(Guid.NewGuid(), assinaturaId, default));
            var cicloAnterior = Assert.Single((await renovacoes.CiclosAsync(usuario, assinaturaId, 1, default))!);
            Assert.Equal("ENCERRADO", (await renovacoes.CicloAsync(usuario, assinaturaId, cicloAnterior.Id, default))!.Status);

            var chaveRenovacao = Guid.NewGuid();
            var renovacao = await fluxo.RenovarAsync(usuario, assinaturaId, chaveRenovacao, default);
            Assert.Equal("AGUARDANDO_PAGAMENTO", renovacao.Checkout!.Status);
            Assert.False((await renovacoes.SituacaoAsync(usuario, assinaturaId, default))!.CheckoutDisponivel);
            Assert.Equal(renovacao.Checkout.TransacaoId, (await fluxo.RenovarAsync(usuario, assinaturaId, chaveRenovacao, default)).Checkout!.TransacaoId);

            relogio.AvancarDias(4);
            Assert.Contains(await worker.ListarVencidasAsync(default), a => a.AssinaturaId == assinaturaId);
            Assert.True(await worker.EncerrarAsync(pendente, default));
            Assert.Equal("SUSPENSA", (await renovacoes.CasoAsync(usuario, assinaturaId, default)).Dados!.Status);
            remoto.Pagamentos[12004] = (renovacao.Checkout.TransacaoId, 25m);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12004, "renova", Assinar(12004, "renova"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12004, "renova", Assinar(12004, "renova"), default));
            var regularizada = (await renovacoes.SituacaoAsync(usuario, assinaturaId, default))!;
            Assert.Equal("ATIVA", regularizada.Status);
            Assert.Null(regularizada.FimTolerancia);
            Assert.Equal(2, (await renovacoes.CiclosAsync(usuario, assinaturaId, 1, default))!.Count);
            Assert.Contains((await renovacoes.EventosAsync(usuario, assinaturaId, 1, default))!,
                e => e.Evento == "REGULARIZACAO_RENOVACAO" && e.StatusAnterior == "SUSPENSA");


            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Planos SET QuantidadeVidasIncluidas = 3 WHERE PlanoId = {anterior.PlanoId};
                UPDATE assinaturas.Planos SET Ativo = 1, DisponivelParaVenda = 1, ValorMensal = 15.00, QuantidadeVidasIncluidas = 2
                WHERE PlanoId = {planoMenor.PlanoId};
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO';
                """);
            db.ChangeTracker.Clear();
            db.AddRange(vidas.Select((id, indice) => new Vida
            {
                VidaId = id, Nome = $"Vida preservada {indice}", DataCriacao = agora.AddSeconds(indice),
                StatusVida = StatusVidaEnum.Ativa
            }));
            await db.SaveChangesAsync();
            db.AddRange(vidas.Select(vida => new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), UsuarioId = usuario, VidaId = vida, DataEntrada = agora,
                Papel = PapelParticipanteVidaEnum.Proprietario
            }));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var mudancas = new DowngradesWeb(db);
            Assert.Contains(await mudancas.OpcoesAsync(usuario, assinaturaId, default), p => p.PlanoId == planoMenor.PlanoId);
            Assert.Equal(1, (await mudancas.ImpactoAsync(usuario, assinaturaId, planoMenor.PlanoId, default))!.VidasExcedentes);
            Assert.Null(await mudancas.ImpactoAsync(Guid.NewGuid(), assinaturaId, planoMenor.PlanoId, default));
            Assert.True(await mudancas.PodeConsultarAsync(usuario, default));
            var cancelada = Guid.NewGuid();
            Assert.Equal(ResultadoFinanceiro.Sucesso,
                (await mudancas.AgendarAsync(usuario, assinaturaId, planoMenor.PlanoId, cancelada, default)).Item1);
            Assert.Equal(ResultadoFinanceiro.Sucesso,
                await mudancas.CancelarAsync(usuario, assinaturaId, cancelada, default));
            var novaMudanca = Guid.NewGuid();
            var criada = await mudancas.AgendarAsync(usuario, assinaturaId, planoMenor.PlanoId, novaMudanca, default);
            Assert.Equal(ResultadoFinanceiro.Sucesso, criada.Item1);
            Assert.Equal(criada.Item2, (await mudancas.AgendarAsync(usuario, assinaturaId, planoMenor.PlanoId, novaMudanca, default)).Item2);
            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await fluxo.PagarDowngradeAsync(usuario, assinaturaId, novaMudanca, Guid.NewGuid(), default)).Resultado);
            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await fluxo.RenovarAsync(usuario, assinaturaId, Guid.NewGuid(), default)).Resultado);
            Assert.Contains(await mudancas.FilaAsync(1, default), a => a.Id == novaMudanca);
            Assert.Equal("AGENDADA", (await mudancas.RegistroAsync(novaMudanca, default))!.Status);
            Assert.True((await mudancas.ResumoAsync(default)).Agendados > 0);
            Assert.Equal(anterior.PlanoId, await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinaturaId)
                .Select(a => a.PlanoId).SingleAsync());

            var fimPago = DateTime.UtcNow.AddMinutes(-1);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Assinaturas SET DataInicioVigencia = {fimPago.AddMonths(-1)}, DataFimPeriodoAtual = {fimPago}
                WHERE AssinaturaId = {assinaturaId};
                UPDATE assinaturas.AlteracoesAgendadas SET AplicarEm = {fimPago} WHERE AlteracaoAgendadaId = {novaMudanca};
                DECLARE @ciclo uniqueidentifier = (SELECT TOP (1) IdentificadorCiclo FROM assinaturas.CiclosAssinatura
                    WHERE AssinaturaId = {assinaturaId} ORDER BY NumeroCiclo DESC);
                UPDATE assinaturas.CiclosAssinatura SET DataInicio = {fimPago.AddMonths(-1)}, DataFim = {fimPago}
                WHERE IdentificadorCiclo = @ciclo;
                UPDATE ia.CiclosCreditos SET DataInicio = {fimPago.AddMonths(-1)}, DataFim = {fimPago}
                WHERE IdentificadorCiclo = @ciclo;
                UPDATE armazenamento.CiclosArmazenamento SET InicioCiclo = {fimPago.AddMonths(-1)}, FimCiclo = {fimPago}
                WHERE TRY_CONVERT(uniqueidentifier, IdentificadorCiclo) = @ciclo;
                """);
            var idempotenciaMudanca = Guid.NewGuid();
            var checkoutMudanca = await fluxo.PagarDowngradeAsync(usuario, assinaturaId, novaMudanca, idempotenciaMudanca, default);
            Assert.Equal(ResultadoFinanceiro.Sucesso, checkoutMudanca.Resultado);
            Assert.Equal(15m, checkoutMudanca.Checkout!.Valor);
            Assert.Equal(ResultadoFinanceiro.Conflito, await mudancas.CancelarAsync(usuario, assinaturaId, novaMudanca, default));
            Assert.Equal(checkoutMudanca.Checkout.TransacaoId, (await fluxo.PagarDowngradeAsync(usuario,
                assinaturaId, novaMudanca, idempotenciaMudanca, default)).Checkout!.TransacaoId);
            remoto.Pagamentos[12005] = (checkoutMudanca.Checkout.TransacaoId, 15m);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12005, "downgrade", Assinar(12005, "downgrade"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12005, "downgrade", Assinar(12005, "downgrade"), default));
            Assert.Equal("APLICADA", (await mudancas.ObterAsync(usuario, assinaturaId, novaMudanca, default))!.Status);
            Assert.Equal(2, (await mudancas.HistoricoAsync(usuario, assinaturaId, 1, default)).Count);
            Assert.Equal(planoMenor.PlanoId, await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinaturaId)
                .Select(a => a.PlanoId).SingleAsync());
            Assert.Equal(2, await db.Vidas.AsNoTracking().CountAsync(v => vidas.Contains(v.VidaId) && v.StatusVida == StatusVidaEnum.Ativa));
            Assert.Equal(StatusVidaEnum.Inativa, await db.Vidas.AsNoTracking().Where(v => v.VidaId == vidas[2])
                .Select(v => v.StatusVida).SingleAsync());


            var meioDoCiclo = await db.Database.SqlQuery<DateTime>($"""
                SELECT DATEADD(second, DATEDIFF(second, c.DataInicio, c.DataFim) / 2, c.DataInicio) AS [Value]
                FROM assinaturas.CiclosAssinatura c JOIN pagamentos.Transacoes t ON t.CicloAssinaturaId = c.CicloAssinaturaId
                WHERE t.TransacaoId = {checkoutMudanca.Checkout.TransacaoId}
                """).SingleAsync();
            var upgrades = new CotacoesUpgradeWeb(db, new RelogioRenovacao(new DateTimeOffset(meioDoCiclo, TimeSpan.Zero)));
            var cotacaoUpgrade = Assert.Single((await upgrades.ListarAsync(usuario, assinaturaId, default))!);
            Assert.Equal(anterior.PlanoId, cotacaoUpgrade.PlanoDestinoId);
            Assert.Equal(5m, cotacaoUpgrade.ValorProporcional);
            Assert.Equal(cotacaoUpgrade, await upgrades.ObterAsync(usuario, assinaturaId, anterior.PlanoId, default));
            Assert.Null(await upgrades.ListarAsync(Guid.NewGuid(), assinaturaId, default));
            Assert.Null(await upgrades.ObterAsync(usuario, assinaturaId, planoMenor.PlanoId, default));
            Assert.Empty((await new CotacoesUpgradeWeb(db, new RelogioRenovacao(cotacaoUpgrade.FimDoCiclo))
                .ListarAsync(usuario, assinaturaId, default))!);

            var espaco = new ComprasEspacoWeb(db);
            Assert.False(await espaco.PodeConsultarAsync(usuario, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT armazenamento.PacotesEspaco (Codigo, Nome, EspacoBytes, ValorMensal)
                VALUES ({codigoPacoteEspaco}, N'Espaço mensal de teste', 2048, 9.90);
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'COMERCIAL.CONSULTAR_COMPRAS_ESPACO';
                """);
            Assert.True(await espaco.PodeConsultarAsync(usuario, default));
            var pacoteEspaco = await db.Database.SqlQuery<int>($"""
                SELECT PacoteEspacoId AS [Value] FROM armazenamento.PacotesEspaco WHERE Codigo = {codigoPacoteEspaco}
                """).SingleAsync();
            Assert.Null(await espaco.CotarAsync(Guid.NewGuid(), pacoteEspaco, default));
            var cotacao = (await espaco.CotarAsync(usuario, pacoteEspaco, default))!;
            Assert.InRange(cotacao.Valor, 0.01m, 9.90m);
            Assert.Equal(2048, cotacao.EspacoBytes);
            var valorEspaco = cotacao.Valor;
            var idCompra = Guid.NewGuid();
            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await fluxo.ComprarEspacoAsync(usuario, pacoteEspaco, valorEspaco + 1, idCompra, default)).Resultado);
            var checkoutEspaco = await fluxo.ComprarEspacoAsync(usuario, pacoteEspaco, valorEspaco, idCompra, default);
            Assert.Equal(ResultadoFinanceiro.Sucesso, checkoutEspaco.Resultado);
            var transacaoEspaco = checkoutEspaco.Checkout!.TransacaoId;
            Assert.Equal(transacaoEspaco,
                (await fluxo.ComprarEspacoAsync(usuario, pacoteEspaco, valorEspaco, idCompra, default)).Checkout!.TransacaoId);
            Assert.Equal("PENDENTE", (await espaco.ObterAsync(usuario, transacaoEspaco, default))!.Estado);
            Assert.Null(await espaco.ObterAsync(Guid.NewGuid(), transacaoEspaco, default));
            var cotaAnterior = (await catalogo.ArmazenamentoAsync(usuario, default))!.CotaAdicionalBytes;
            remoto.Pagamentos[12006] = (transacaoEspaco, valorEspaco);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12006, "espaco", Assinar(12006, "espaco"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12006, "espaco", Assinar(12006, "espaco"), default));
            Assert.Equal(cotaAnterior + 2048, (await catalogo.ArmazenamentoAsync(usuario, default))!.CotaAdicionalBytes);
            Assert.Contains(await espaco.ListarAsync(usuario, "ATIVA", 1, default), c => c.TransacaoId == transacaoEspaco);
            Assert.True((await espaco.ResumoAsync(default)).Vigentes > 0);
            Assert.Contains((await espaco.EventosAsync(usuario, transacaoEspaco, 1, default))!, e => e.Evento == "CONFIRMACAO");
            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, transacaoEspaco,
                new() { Valor = valorEspaco, Idempotencia = Guid.NewGuid() }, default)).Estorno!.Status);
            Assert.Equal(cotaAnterior, (await catalogo.ArmazenamentoAsync(usuario, default))!.CotaAdicionalBytes);
            Assert.Equal("ESTORNADA", (await espaco.ObterAsync(usuario, transacaoEspaco, default))!.Estado);

            var tardia = (await fluxo.ComprarEspacoAsync(usuario, pacoteEspaco, valorEspaco, Guid.NewGuid(), default)).Checkout!.TransacaoId;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE f SET StatusCiclo = 'ENCERRADO' FROM armazenamento.CiclosArmazenamento f
                JOIN armazenamento.ComprasEspacoWeb c ON c.CicloArmazenamentoId = f.CicloArmazenamentoId
                WHERE c.TransacaoId = {tardia};
                """);
            remoto.Pagamentos[12007] = (tardia, valorEspaco);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12007, "espaco-tardio", Assinar(12007, "espaco-tardio"), default));
            Assert.Equal("SEM_COTA", (await espaco.ObterAsync(null, tardia, default))!.Estado);
            Assert.Contains(await espaco.ListarAsync(null, "SEM_COTA", 1, default), c => c.TransacaoId == tardia);
            var conciliacao = new ConciliacaoAdicionais(db);
            Assert.Null(await conciliacao.ObterAsync(transacaoEspaco, default));
            Assert.False(await conciliacao.PodeConsultarAsync(usuario, default));
            var caso = (await conciliacao.ObterAsync(tardia, default))!;
            Assert.Equal("PENDENTE", caso.Estado);
            Assert.Equal(ResultadoFinanceiro.Proibido, (await conciliacao.AtribuirAsync(usuario, tardia, true, caso.VersaoRegistro, default)).Item1);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('FINANCEIRO.CONSULTAR_CONCILIACAO_ADICIONAIS','FINANCEIRO.GERIR_CONCILIACAO_ADICIONAIS');
                """);
            Assert.True(await conciliacao.PodeConsultarAsync(usuario, default));
            Assert.Contains(await conciliacao.FilaAsync("PENDENTE", false, 1, default), c => c.TransacaoId == tardia);
            Assert.True((await conciliacao.ResumoAsync(default)).Pendentes > 0);
            Assert.Null(await conciliacao.DoTitularAsync(Guid.NewGuid(), tardia, default));
            Assert.Equal("PENDENTE", (await conciliacao.DoTitularAsync(usuario, tardia, default))!.Estado);
            var chaveEstorno = Guid.NewGuid();
            Assert.Equal(ResultadoFinanceiro.Conflito, (await fluxo.EstornarAdicionalEmConciliacaoAsync(usuario, tardia,
                chaveEstorno, "Espaço indisponível", default)).Resultado);
            var atribuicao = await conciliacao.AtribuirAsync(usuario, tardia, true, caso.VersaoRegistro, default);
            Assert.Equal("EM_ANALISE", atribuicao.Item2!.Estado);
            Assert.Equal(ResultadoFinanceiro.Conflito, (await conciliacao.AtribuirAsync(usuario, tardia, false, caso.VersaoRegistro, default)).Item1);
            var chaveAnotacao = Guid.NewGuid();
            for (var tentativa = 0; tentativa < 2; tentativa++)
                Assert.Equal(ResultadoFinanceiro.Sucesso, await conciliacao.AnotarAsync(usuario, tardia, chaveAnotacao, "Ciclo encerrado", default));
            Assert.Equal(ResultadoFinanceiro.Conflito, await conciliacao.AnotarAsync(usuario, tardia, chaveAnotacao, "Outra anotação", default));
            Assert.Single((await conciliacao.HistoricoAsync(tardia, 1, default))!, e => e.Tipo == "ANOTACAO");
            var liberacao = await conciliacao.AtribuirAsync(usuario, tardia, false, atribuicao.Item2.VersaoRegistro, default);
            Assert.Equal("PENDENTE", liberacao.Item2!.Estado);
            Assert.Equal(ResultadoFinanceiro.Sucesso, (await conciliacao.AtribuirAsync(usuario, tardia, true, liberacao.Item2.VersaoRegistro, default)).Item1);

            remoto.Pendente = true;
            Assert.Equal("PROCESSANDO", (await fluxo.EstornarAdicionalEmConciliacaoAsync(usuario, tardia,
                chaveEstorno, "Espaço indisponível", default)).Estorno!.Status);
            Assert.Equal("EM_ESTORNO", (await conciliacao.DoTitularAsync(usuario, tardia, default))!.Estado);
            remoto.Pendente = false;
            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAdicionalEmConciliacaoAsync(usuario, tardia,
                chaveEstorno, "Espaço indisponível", default)).Estorno!.Status);
            Assert.Equal("CONCLUIDO", Assert.Single((await conciliacao.EstornosAsync(tardia, 1, default))!).Estado);
            Assert.Equal("RESOLVIDA", (await conciliacao.DoTitularAsync(usuario, tardia, default))!.Estado);
            Assert.Equal("ESTORNADA", (await espaco.ObterAsync(usuario, tardia, default))!.Estado);


            var vagas = new ComprasVagasWeb(db, TimeProvider.System);
            Assert.False(await vagas.PodeConsultarAsync(usuario, default));
            Assert.Null(await vagas.CotarAsync(usuario, 1, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('COMERCIAL.CONSULTAR_VAGAS_WEB','COMERCIAL.GERIR_PRECO_VAGAS_WEB');
                """);
            var preco = await vagas.AlterarPrecoAsync(usuario, planoMenor.PlanoId, 10m, true, null, "Preço fictício para teste", default);
            Assert.Equal(ResultadoFinanceiro.Sucesso, preco.Item1);
            Assert.Equal(10m, (await vagas.PrecoAsync(planoMenor.PlanoId, default))!.ValorMensal);
            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await vagas.AlterarPrecoAsync(usuario, planoMenor.PlanoId, 12m, true, null, "Versão antiga de teste", default)).Item1);

            var valorVaga = (await vagas.CotarAsync(usuario, 1, default))!.Valor;
            var capacidade = new CalculadorCapacidadeVida(db);
            Assert.Equal(2, (await capacidade.CalcularAsync(usuario)).LimiteTotal);
            var chaveVaga = Guid.NewGuid();
            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await fluxo.ComprarVagasAsync(usuario, 1, valorVaga + 1m, chaveVaga, default)).Resultado);
            var vaga = (await fluxo.ComprarVagasAsync(usuario, 1, valorVaga, chaveVaga, default)).Checkout!.TransacaoId;
            Assert.Equal(vaga, (await fluxo.ComprarVagasAsync(usuario, 1, valorVaga, chaveVaga, default)).Checkout!.TransacaoId);
            Assert.Equal("PENDENTE", (await vagas.ObterAsync(usuario, vaga, default))!.Estado);
            remoto.Pagamentos[12008] = (vaga, valorVaga);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12008, "vaga", Assinar(12008, "vaga"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12008, "vaga", Assinar(12008, "vaga"), default));
            Assert.Equal(3, (await capacidade.CalcularAsync(usuario)).LimiteTotal);
            Assert.Contains(await vagas.ListarAsync(usuario, "ATIVA", 1, default), v => v.TransacaoId == vaga);
            Assert.Contains((await vagas.EventosAsync(usuario, vaga, 1, default))!, e => e.Evento == "CONFIRMACAO");
            Assert.Null(await vagas.ObterAsync(Guid.NewGuid(), vaga, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Vidas SET StatusVida = 1, DataInativacao = NULL WHERE VidaId = {vidas[2]};
                """);
            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, vaga,
                new() { Valor = valorVaga, Idempotencia = Guid.NewGuid() }, default)).Estorno!.Status);
            Assert.Equal(2, (await capacidade.CalcularAsync(usuario)).LimiteTotal);
            Assert.Equal(StatusVidaEnum.Inativa, await db.Vidas.AsNoTracking().Where(v => v.VidaId == vidas[2]).Select(v => v.StatusVida).SingleAsync());

            var expira = (await fluxo.ComprarVagasAsync(usuario, 1, valorVaga, Guid.NewGuid(), default)).Checkout!.TransacaoId;
            remoto.Pagamentos[12009] = (expira, valorVaga);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12009, "vaga-expira", Assinar(12009, "vaga-expira"), default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Vidas SET StatusVida = 1, DataInativacao = NULL WHERE VidaId = {vidas[2]};
                UPDATE assinaturas.ComprasVagasWeb SET ValidaAte = DATEADD(day, -1, SYSUTCDATETIME()) WHERE TransacaoId = {expira};
                """);
            Assert.Contains(usuario, await vagas.ContasComExpiracaoAsync(default));
            await vagas.ExpirarAsync(usuario, default);
            await vagas.ExpirarAsync(usuario, default);
            Assert.Equal("EXPIRADA", (await vagas.ObterAsync(usuario, expira, default))!.Estado);
            Assert.Equal(StatusVidaEnum.Inativa, await db.Vidas.AsNoTracking().Where(v => v.VidaId == vidas[2]).Select(v => v.StatusVida).SingleAsync());

            var semVaga = (await fluxo.ComprarVagasAsync(usuario, 1, valorVaga, Guid.NewGuid(), default)).Checkout!.TransacaoId;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.ComprasVagasWeb SET ValidaAte = DATEADD(day, -1, SYSUTCDATETIME()) WHERE TransacaoId = {semVaga};
                """);
            remoto.Pagamentos[12010] = (semVaga, valorVaga);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12010, "vaga-tardia", Assinar(12010, "vaga-tardia"), default));
            Assert.Contains(await vagas.ListarAsync(null, "SEM_VAGAS", 1, default), v => v.TransacaoId == semVaga);
            Assert.Equal(2, (await capacidade.CalcularAsync(usuario)).LimiteTotal);
            Assert.Equal("PENDENTE", (await conciliacao.ObterAsync(semVaga, default))!.Estado);
            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, semVaga,
                new() { Valor = valorVaga, Idempotencia = Guid.NewGuid() }, default)).Estorno!.Status);
            Assert.Equal("RESOLVIDA", (await conciliacao.ObterAsync(semVaga, default))!.Estado);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE f SET StatusCiclo = 'ATIVO' FROM armazenamento.CiclosArmazenamento f
                JOIN armazenamento.ComprasEspacoWeb c ON c.CicloArmazenamentoId = f.CicloArmazenamentoId
                WHERE c.TransacaoId = {tardia};
                """);
            var cotacoesAtuais = new CotacoesUpgradeWeb(db, TimeProvider.System);
            var valorUpgrade = (await cotacoesAtuais.ObterAsync(usuario, assinaturaId, anterior.PlanoId, default))!.ValorProporcional;
            var checkoutSemAplicacao = (await fluxo.CriarCheckoutUpgradeAsync(usuario, assinaturaId, anterior.PlanoId,
                valorUpgrade, Guid.NewGuid(), default)).Checkout!;
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE assinaturas.Planos SET ValorMensal = 26 WHERE PlanoId = {anterior.PlanoId}");
            remoto.Pagamentos[12012] = (checkoutSemAplicacao.TransacaoId, valorUpgrade);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12012, "upgrade-sem-aplicacao", Assinar(12012, "upgrade-sem-aplicacao"), default));
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE assinaturas.Planos SET ValorMensal = 25 WHERE PlanoId = {anterior.PlanoId}");
            Assert.Null(await fluxo.ListarUpgradesSemAplicacaoAsync(Guid.NewGuid(), 1, default));
            Assert.Contains((await fluxo.ListarUpgradesSemAplicacaoAsync(usuario, 1, default))!,
                item => item.TransacaoId == checkoutSemAplicacao.TransacaoId && item.Estado == "SEM_APLICACAO");
            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, checkoutSemAplicacao.TransacaoId,
                new() { Valor = valorUpgrade, Idempotencia = Guid.NewGuid() }, default)).Estorno!.Status);
            Assert.DoesNotContain((await fluxo.ListarUpgradesSemAplicacaoAsync(usuario, 1, default))!,
                item => item.TransacaoId == checkoutSemAplicacao.TransacaoId);
            valorUpgrade = (await cotacoesAtuais.ObterAsync(usuario, assinaturaId, anterior.PlanoId, default))!.ValorProporcional;
            var chaveUpgrade = Guid.NewGuid();
            Assert.Equal(ResultadoFinanceiro.Conflito, (await fluxo.CriarCheckoutUpgradeAsync(usuario, assinaturaId,
                anterior.PlanoId, valorUpgrade + 1m, chaveUpgrade, default)).Resultado);
            var upgrade = (await fluxo.CriarCheckoutUpgradeAsync(usuario, assinaturaId,
                anterior.PlanoId, valorUpgrade, chaveUpgrade, default)).Checkout!.TransacaoId;
            Assert.Equal(upgrade, (await fluxo.CriarCheckoutUpgradeAsync(usuario, assinaturaId,
                anterior.PlanoId, valorUpgrade, chaveUpgrade, default)).Checkout!.TransacaoId);
            Assert.Null(await fluxo.ObterUpgradeAsync(Guid.NewGuid(), assinaturaId, upgrade, default));
            Assert.Equal("AGUARDANDO", (await fluxo.ObterUpgradeAsync(usuario, assinaturaId, upgrade, default))!.Estado);

            remoto.Pagamentos[12011] = (upgrade, valorUpgrade);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12011, "upgrade", Assinar(12011, "upgrade"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12011, "upgrade-reenvio", Assinar(12011, "upgrade-reenvio"), default));
            var aplicado = (await fluxo.ObterUpgradeAsync(usuario, assinaturaId, upgrade, default))!;
            Assert.Contains((await fluxo.ListarUpgradesAsync(usuario, assinaturaId, 1, default))!, item => item == aplicado);
            Assert.Equal("APLICADO", aplicado.Estado);
            Assert.Equal("PAGA", aplicado.StatusPagamento);
            Assert.Equal(cotacaoUpgrade.CicloId, aplicado.CicloId);
            Assert.Equal(cotacaoUpgrade.FimDoCiclo.UtcDateTime, await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinaturaId)
                .Select(a => a.DataFimPeriodoAtual).SingleAsync());
            Assert.Equal(anterior.PlanoId, await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinaturaId)
                .Select(a => a.PlanoId).SingleAsync());
            Assert.Equal(ResultadoFinanceiro.Conflito, (await fluxo.EstornarAsync(usuario, checkoutMudanca.Checkout.TransacaoId,
                new() { Valor = 15m, Idempotencia = Guid.NewGuid() }, default)).Resultado);

            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, upgrade,
                new() { Valor = valorUpgrade, Idempotencia = Guid.NewGuid() }, default)).Estorno!.Status);
            Assert.NotNull((await fluxo.ObterUpgradeAsync(usuario, assinaturaId, upgrade, default))!.RevertidoEm);
            Assert.Equal(planoMenor.PlanoId, await db.Assinaturas.AsNoTracking().Where(a => a.AssinaturaId == assinaturaId)
                .Select(a => a.PlanoId).SingleAsync());

            var selecoes = new SelecaoAdicionaisRenovacao(db);
            var selecionada = await selecoes.SalvarAsync(usuario, assinaturaId, 2, pacoteEspaco, null, default);
            Assert.Equal(ResultadoFinanceiro.Sucesso, selecionada.Resultado);
            var cotada = (await selecoes.CotarAsync(usuario, assinaturaId, default)).Dados!;
            var sessao = Sessao.Criar(usuario, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            using var fabricaBase = new FabricaApi(conexao, new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options);
            using var fabrica = fabricaBase.WithWebHostBuilder(host => host.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<GatewayPagamento>();
                servicos.AddSingleton<GatewayPagamento>(new MercadoPago(http, config));
            }));
            using var clienteRenovacao = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            Autenticar(clienteRenovacao, sessao);
            var rotaAdicionais = $"/api/comercial/assinaturas/{assinaturaId}/renovacao/adicionais";
            var confirmacao = new { idempotencia = Guid.NewGuid(), selecionada.Dados!.Versao, valorEsperado = cotada.Total };
            using var divergente = await clienteRenovacao.PostAsJsonAsync(rotaAdicionais + "/checkout",
                confirmacao with { valorEsperado = cotada.Total + 1 });
            Assert.Equal(HttpStatusCode.Conflict, divergente.StatusCode);
            using var retorno = await clienteRenovacao.PostAsJsonAsync(rotaAdicionais + "/checkout", confirmacao);
            Assert.True(retorno.IsSuccessStatusCode, await retorno.Content.ReadAsStringAsync());
            var checkoutAdicionais = (await retorno.Content.ReadFromJsonAsync<CheckoutResponse>())!;
            var transacaoAdicionais = checkoutAdicionais.TransacaoId;
            Assert.Equal(ResultadoFinanceiro.Conflito,
                (await fluxo.RenovarAsync(usuario, assinaturaId, confirmacao.idempotencia, default)).Resultado);
            using var repetida = await clienteRenovacao.PostAsJsonAsync(rotaAdicionais + "/checkout", confirmacao);
            Assert.Equal(transacaoAdicionais, (await repetida.Content.ReadFromJsonAsync<CheckoutResponse>())!.TransacaoId);
            remoto.Pagamentos[12013] = (transacaoAdicionais, cotada.Total);
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12013, "renova-adicionais", Assinar(12013, "renova-adicionais"), default));
            Assert.True(await fluxo.ProcessarNotificacaoAsync(12013, "renova-adicionais-2", Assinar(12013, "renova-adicionais-2"), default));
            var pago = (await clienteRenovacao.GetFromJsonAsync<AdicionaisRenovacaoPagos>($"{rotaAdicionais}/pagamentos/{transacaoAdicionais}"))!;
            Assert.Equal("PAGA", pago.Status);
            Assert.Equal(2, pago.Vagas);
            Assert.Equal(2048L, pago.EspacoBytes);
            var cicloPago = pago.CicloAssinaturaId!.Value;
            Assert.Equal(2048L, await db.Database.SqlQuery<long>($"""
                SELECT CotaAdicionalBytes AS [Value] FROM armazenamento.CiclosArmazenamento
                WHERE UsuarioId = {usuario} AND IdentificadorCiclo = {cicloPago.ToString("D")}
                """).SingleAsync());
            var inicioPago = await db.Database.SqlQuery<DateTime>($"""
                SELECT DataInicio AS [Value] FROM assinaturas.CiclosAssinatura WHERE CicloAssinaturaId = {cicloPago}
                """).SingleAsync();
            var capacidadeAdicionais = new CalculadorCapacidadeVida(db, new RelogioRenovacao(new DateTimeOffset(inicioPago, TimeSpan.Zero)));
            Assert.Equal(planoMenor.QuantidadeVidasIncluidas + 2, (await capacidadeAdicionais.CalcularAsync(usuario, default)).LimiteTotal);
            Assert.Equal("CONCLUIDO", (await fluxo.EstornarAsync(usuario, transacaoAdicionais,
                new() { Valor = cotada.Total, Idempotencia = Guid.NewGuid() }, default)).Estorno!.Status);
            Assert.Equal("ENCERRADO", await db.Database.SqlQuery<string>($"""
                SELECT StatusCiclo AS [Value] FROM armazenamento.CiclosArmazenamento
                WHERE UsuarioId = {usuario} AND IdentificadorCiclo = {cicloPago.ToString("D")}
                """).SingleAsync());

            using var clienteFake = fabricaBase.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            Autenticar(clienteFake, sessao);
            var compraFake = new { tipo = "CREDITOS", produtoId = pacote, idempotencia = Guid.NewGuid() };
            using var criadaFake = await clienteFake.PostAsJsonAsync("/api/comercial/checkout", compraFake);
            Assert.True(criadaFake.IsSuccessStatusCode, await criadaFake.Content.ReadAsStringAsync());
            var checkoutFake = (await criadaFake.Content.ReadFromJsonAsync<CheckoutResponse>())!;
            Assert.True(checkoutFake.Simulado);
            Assert.Null(checkoutFake.UrlCheckout);
            Assert.Equal("AGUARDANDO_PAGAMENTO", checkoutFake.Status);

            var rotaFake = $"/api/comercial/pagamentos/{checkoutFake.TransacaoId}/simulacao";
            using var confirmada = await clienteFake.PostAsJsonAsync(rotaFake, new { aprovar = true });
            Assert.True(confirmada.IsSuccessStatusCode, await confirmada.Content.ReadAsStringAsync());
            using var repeticaoFake = await clienteFake.PostAsJsonAsync(rotaFake, new { aprovar = true });
            Assert.Equal(HttpStatusCode.NoContent, repeticaoFake.StatusCode);
            using var recusadaDepois = await clienteFake.PostAsJsonAsync(rotaFake, new { aprovar = false });
            Assert.Equal(HttpStatusCode.Conflict, recusadaDepois.StatusCode);
            Assert.Equal("FAKE", await db.Database.SqlQuery<string>($"""
                SELECT p.Codigo AS [Value] FROM pagamentos.Transacoes t JOIN pagamentos.Provedores p
                    ON p.ProvedorPagamentoId = t.ProvedorPagamentoId
                WHERE t.TransacaoId = {checkoutFake.TransacaoId} AND t.StatusTransacao = 'PAGA'
                """).SingleAsync());

            var estornoFake = new { idempotencia = Guid.NewGuid(), valor = checkoutFake.Valor };
            using var estornadaFake = await clienteFake.PostAsJsonAsync(
                $"/api/admin/pagamentos/{checkoutFake.TransacaoId}/estornos", estornoFake);
            Assert.True(estornadaFake.IsSuccessStatusCode, await estornadaFake.Content.ReadAsStringAsync());
            Assert.Equal("CONCLUIDO", (await estornadaFake.Content.ReadFromJsonAsync<EstornoResponse>())!.Status);

            using var outraCompra = await clienteFake.PostAsJsonAsync("/api/comercial/checkout",
                compraFake with { idempotencia = Guid.NewGuid() });
            var outroCheckout = (await outraCompra.Content.ReadFromJsonAsync<CheckoutResponse>())!;
            var outraRota = $"/api/comercial/pagamentos/{outroCheckout.TransacaoId}/simulacao";
            using var recusa = await clienteFake.PostAsJsonAsync(outraRota, new { aprovar = false });
            Assert.Equal(HttpStatusCode.NoContent, recusa.StatusCode);
            using var aposRecusa = await clienteFake.PostAsJsonAsync(outraRota, new { aprovar = true });
            Assert.Equal(HttpStatusCode.Conflict, aposRecusa.StatusCode);

            var rotaRenovacaoFake = $"/api/comercial/assinaturas/{assinaturaId}/renovacao/checkout";
            using var renovacaoFake = await clienteFake.PostAsJsonAsync(rotaRenovacaoFake, new { idempotencia = Guid.NewGuid() });
            Assert.True(renovacaoFake.IsSuccessStatusCode, await renovacaoFake.Content.ReadAsStringAsync());
            var cicloFake = (await renovacaoFake.Content.ReadFromJsonAsync<CheckoutResponse>())!;
            Assert.True(cicloFake.Simulado);
            using var renovadaFake = await clienteFake.PostAsJsonAsync(
                $"/api/comercial/pagamentos/{cicloFake.TransacaoId}/simulacao", new { aprovar = true });
            Assert.Equal(HttpStatusCode.NoContent, renovadaFake.StatusCode);
            Assert.Equal("FAKE", await db.Database.SqlQuery<string>($"""
                SELECT a.ProvedorPagamento AS [Value] FROM assinaturas.Assinaturas a
                JOIN pagamentos.Transacoes t ON t.AssinaturaId = a.AssinaturaId
                WHERE t.TransacaoId = {cicloFake.TransacaoId} AND t.StatusTransacao = 'PAGA'
                """).SingleAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.PoliticaRenovacaoWeb SET ToleranciaDias = 0 WHERE PoliticaId = 1;
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {usuario};
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {usuario};
                DELETE pagamentos.Webhooks WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE pagamentos.Reembolsos WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE pagamentos.EventosConciliacaoAdicional WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE pagamentos.ConciliacoesAdicionais WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE pagamentos.HistoricoTransacoes WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE armazenamento.ComprasEspacoWeb WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE armazenamento.MovimentacoesEspaco WHERE UsuarioId = {usuario};
                DELETE assinaturas.SelecaoAdicionaisRenovacao WHERE AssinaturaId IN
                    (SELECT AssinaturaId FROM assinaturas.Assinaturas WHERE UsuarioId = {usuario});
                DELETE assinaturas.AdicionaisPagosRenovacao WHERE TransacaoId IN
                    (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE armazenamento.PacotesEspaco WHERE Codigo = {codigoPacoteEspaco};
                DELETE seguranca.Sessoes WHERE UsuarioId = {usuario};
                DELETE assinaturas.ComprasVagasWeb WHERE TransacaoId IN (SELECT TransacaoId FROM pagamentos.Transacoes WHERE UsuarioId = {usuario});
                DELETE assinaturas.PrecosVagasWeb WHERE PlanoId = {planoMenor.PlanoId};
                DELETE pagamentos.Transacoes WHERE UsuarioId = {usuario};
                DELETE assinaturas.HistoricoAssinaturas WHERE UsuarioId = {usuario};
                DELETE assinaturas.CiclosAssinatura WHERE AssinaturaId IN (SELECT AssinaturaId FROM assinaturas.Assinaturas WHERE UsuarioId = {usuario});
                DELETE assinaturas.AlteracoesAgendadas WHERE SolicitadaPorUsuarioId = {usuario};
                DELETE assinaturas.Assinaturas WHERE UsuarioId = {usuario};
                DELETE ia.MovimentacoesCreditos WHERE UsuarioId = {usuario};
                DELETE ia.Consumo WHERE UsuarioId = {usuario};
                DELETE ia.CiclosCreditos WHERE UsuarioId = {usuario};
                DELETE ia.Modelos WHERE ModeloId = {modeloIa};
                DELETE ia.Provedores WHERE ProvedorId = {provedorIa};
                DELETE ia.SaldosCreditosAdicionais WHERE UsuarioId = {usuario};
                DELETE ia.ComprasCreditos WHERE UsuarioId = {usuario};
                DELETE ia.PacotesCreditos WHERE PacoteCreditoId = {pacote};
                DELETE armazenamento.CiclosArmazenamento WHERE UsuarioId = {usuario};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {operador};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {operador};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE vidas.Participantes WHERE VidaId IN ({vidas[0]}, {vidas[1]}, {vidas[2]});
                DELETE vidas.Vidas WHERE VidaId IN ({vidas[0]}, {vidas[1]}, {vidas[2]});
                UPDATE assinaturas.Planos SET QuantidadeVidasIncluidas = {anterior.QuantidadeVidasIncluidas}
                WHERE PlanoId = {anterior.PlanoId};
                UPDATE assinaturas.Planos SET QuantidadeVidasIncluidas = {planoMenor.QuantidadeVidasIncluidas},
                    Ativo = {planoMenor.Ativo}, DisponivelParaVenda = {planoMenor.DisponivelParaVenda}, ValorMensal = {planoMenor.ValorMensal}
                WHERE PlanoId = {planoMenor.PlanoId};
                UPDATE pagamentos.Provedores SET Ativo = {provedor.Ativo},
                    DisponivelParaNovasTransacoes = {provedor.DisponivelParaNovasTransacoes}
                WHERE ProvedorPagamentoId = {provedor.ProvedorPagamentoId};
                UPDATE assinaturas.Planos SET ValorMensal = {anterior.ValorMensal}, Ativo = {anterior.Ativo},
                    DisponivelParaVenda = {anterior.DisponivelParaVenda} WHERE PlanoId = {anterior.PlanoId};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario).ExecuteDeleteAsync();
        }
    }

    private static string Assinar(long id, string requisicao)
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var manifesto = FormattableString.Invariant($"id:{id};request-id:{requisicao};ts:{ts};");
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(ChaveWebhook), Encoding.UTF8.GetBytes(manifesto));
        return FormattableString.Invariant($"ts={ts},v1={Convert.ToHexString(hash)}");
    }

    private sealed class MercadoPagoSimulado : HttpMessageHandler
    {
        public Dictionary<long, (Guid Transacao, decimal Valor)> Pagamentos { get; } = [];
        public HashSet<Guid> Preferencias { get; } = [];
        public Dictionary<string, long> Estornos { get; } = [];
        private Dictionary<long, decimal> ValoresEstornos { get; } = [];
        public bool Pendente { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("api.mercadopago.com", request.RequestUri?.Host);
            var rota = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (rota[0] == "checkout")
            {
                using var corpo = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                var id = Guid.Parse(corpo.RootElement.GetProperty("external_reference").GetString()!);
                Assert.True(Preferencias.Add(id));
                return Resposta(new { sandbox_init_point = $"https://sandbox.mercadopago.example/{id:N}" });
            }

            var pagamento = long.Parse(rota[2], CultureInfo.InvariantCulture);
            if (request.Method == HttpMethod.Get && rota.Length == 3)
            {
                var item = Pagamentos[pagamento];
                return Resposta(new
                {
                    id = pagamento, collector_id = 77, live_mode = false, status = "approved",
                    external_reference = item.Transacao.ToString("D"), transaction_amount = item.Valor, currency_id = "BRL"
                });
            }

            if (request.Method == HttpMethod.Get)
            {
                var id = long.Parse(rota[4], CultureInfo.InvariantCulture);
                return Resposta(new { id, payment_id = pagamento, status = "approved", amount = ValoresEstornos[id] });
            }

            using var estorno = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var chave = Assert.Single(request.Headers.GetValues("X-Idempotency-Key"));
            var referencia = 100L + Estornos.Count;
            Assert.True(Estornos.TryAdd(chave, referencia));
            var valor = estorno.RootElement.GetProperty("amount").GetDecimal();
            ValoresEstornos.Add(referencia, valor);
            return Resposta(new { id = referencia, payment_id = pagamento, status = Pendente ? "in_process" : "approved", amount = valor });
        }

        private static HttpResponseMessage Resposta(object dados) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(dados) };
    }
}
