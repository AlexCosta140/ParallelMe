using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class VerificacaoLojasSqlIntegrationTests
{
    [Fact]
    public async Task ConfereTitularAplicativoEProdutoNoServidorDeCadaLoja()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var titular = NovoUsuario();
        var terceiro = NovoUsuario();
        var app = "br.parallelme.teste." + Guid.NewGuid().ToString("N");
        var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "A");
        using var chaveGoogle = RSA.Create(2048);
        using var chaveApple = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var vinculo = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["GooglePlay:Aplicativo"] = app,
            ["GooglePlay:ContaServico"] = "teste@example.invalid",
            ["GooglePlay:ChavePrivada"] = chaveGoogle.ExportPkcs8PrivateKeyPem(),
            ["GooglePlay:ChaveVinculo"] = vinculo,
            ["AppStore:Aplicativo"] = app,
            ["AppStore:Emissor"] = "emissor-teste",
            ["AppStore:IdChave"] = "chave-teste",
            ["AppStore:ChavePrivada"] = chaveApple.ExportPkcs8PrivateKeyPem(),
            ["AppStore:ChaveVinculo"] = vinculo,
            ["AppStore:Ambiente"] = "Sandbox"
        }).Build();

        var simulado = new LojasSimuladas(app);
        using var http = new HttpClient(simulado);
        using var fabricaBase = new FabricaApi(conexao, opcoes);
        using var fabrica = fabricaBase.WithWebHostBuilder(host => host.ConfigureTestServices(servicos =>
        {
            servicos.RemoveAll<VerificacaoGooglePlay>();
            servicos.RemoveAll<VerificacaoAppStore>();
            servicos.AddScoped(s => new VerificacaoGooglePlay(http, config, s.GetRequiredService<ParallelMeDbContext>()));
            servicos.AddScoped(s => new VerificacaoAppStore(http, config, s.GetRequiredService<ParallelMeDbContext>()));
        }));
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var alheio = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string google = "/api/comercial/lojas/google-play";
        const string apple = "/api/comercial/lojas/app-store";

        try
        {
            db.AddRange(titular, terceiro);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(titular.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoAlheia = Sessao.Criar(terceiro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoAlheia);
            await db.SaveChangesAsync();
            Autenticar(cliente, sessao);
            Autenticar(alheio, sessaoAlheia);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT assinaturas.ProdutosLojas (ProdutoLojaId, Loja, Aplicativo, Produto, PlanoBase, PlanoId, Ativo)
                VALUES (NEWID(), 'GOOGLE_PLAY', {app}, 'parallelme', 'mensal', {plano.PlanoId}, 1),
                    (NEWID(), 'APP_STORE', {app}, 'parallelme.mensal', '', {plano.PlanoId}, 1);
                """);

            simulado.TitularGoogle = (await cliente.GetFromJsonAsync<VinculoGooglePlay>(google + "/vinculo"))!.ObfuscatedAccountId;
            simulado.TitularApple = (await cliente.GetFromJsonAsync<VinculoAppStore>(apple + "/vinculo"))!.AppAccountToken;
            Assert.Equal(64, simulado.TitularGoogle.Length);
            Assert.NotEqual(titular.UsuarioId, simulado.TitularApple);

            var pedidoGoogle = new { tokenCompra = "compra-teste" };
            using var outroGoogle = await alheio.PostAsJsonAsync(google + "/verificacoes", pedidoGoogle);
            Assert.Equal(HttpStatusCode.NotFound, outroGoogle.StatusCode);
            using var corretoGoogle = await cliente.PostAsJsonAsync(google + "/verificacoes", pedidoGoogle);
            Assert.True(corretoGoogle.IsSuccessStatusCode, await corretoGoogle.Content.ReadAsStringAsync());
            var compraGoogle = (await corretoGoogle.Content.ReadFromJsonAsync<CompraGooglePlayVerificada>())!;
            Assert.True(compraGoogle.Ativa);
            Assert.True(compraGoogle.Teste);
            Assert.Equal("A", compraGoogle.Plano);

            var pedidoApple = new { transacao = "1234567" };
            using var outraApple = await alheio.PostAsJsonAsync(apple + "/verificacoes", pedidoApple);
            Assert.Equal(HttpStatusCode.NotFound, outraApple.StatusCode);
            using var corretaApple = await cliente.PostAsJsonAsync(apple + "/verificacoes", pedidoApple);
            Assert.True(corretaApple.IsSuccessStatusCode, await corretaApple.Content.ReadAsStringAsync());
            var compraApple = (await corretaApple.Content.ReadFromJsonAsync<CompraAppStoreVerificada>())!;
            Assert.True(compraApple.Ativa);
            Assert.Equal("Sandbox", compraApple.Ambiente);
            simulado.RevogadaApple = true;
            using var revogada = await cliente.PostAsJsonAsync(apple + "/verificacoes", pedidoApple);
            Assert.False((await revogada.Content.ReadFromJsonAsync<CompraAppStoreVerificada>())!.Ativa);
            Assert.False(await db.Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM assinaturas.Assinaturas WHERE UsuarioId = {titular.UsuarioId}
                """).AnyAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE assinaturas.ProdutosLojas WHERE Aplicativo = {app};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({titular.UsuarioId}, {terceiro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({titular.UsuarioId}, {terceiro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({titular.UsuarioId}, {terceiro.UsuarioId});
                """);
        }
    }

    private sealed class LojasSimuladas(string aplicativo) : HttpMessageHandler
    {
        public string TitularGoogle { get; set; } = "";
        public Guid TitularApple { get; set; }
        public bool RevogadaApple { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            if (uri.Host == "oauth2.googleapis.com")
            {
                Assert.Equal("/token", uri.AbsolutePath);
                Assert.Contains("assertion=", await request.Content!.ReadAsStringAsync(ct));
                return Json(new { access_token = "token-oauth-simulado" });
            }
            var expira = DateTimeOffset.UtcNow.AddDays(1);
            if (uri.Host == "androidpublisher.googleapis.com")
            {
                Assert.Equal($"/androidpublisher/v3/applications/{aplicativo}/purchases/subscriptionsv2/tokens/compra-teste", uri.AbsolutePath);
                Assert.Equal("token-oauth-simulado", request.Headers.Authorization?.Parameter);
                return Json(new
                {
                    externalAccountIdentifiers = new { obfuscatedExternalAccountId = TitularGoogle },
                    subscriptionState = "SUBSCRIPTION_STATE_ACTIVE",
                    lineItems = new[] { new { productId = "parallelme", expiryTime = expira, offerDetails = new { basePlanId = "mensal" } } },
                    testPurchase = new { }
                });
            }
            Assert.Equal("api.storekit-sandbox.apple.com", uri.Host);
            Assert.Equal("/inApps/v1/subscriptions/1234567", uri.AbsolutePath);
            Assert.Equal(3, request.Headers.Authorization?.Parameter?.Split('.').Length);
            var dados = new Dictionary<string, object>
            {
                ["transactionId"] = "1234567",
                ["originalTransactionId"] = "1234567",
                ["bundleId"] = aplicativo,
                ["environment"] = "Sandbox",
                ["productId"] = "parallelme.mensal",
                ["appAccountToken"] = TitularApple,
                ["expiresDate"] = expira.ToUnixTimeMilliseconds()
            };
            if (RevogadaApple)
                dados["revocationDate"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(dados)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return Json(new
            {
                environment = "Sandbox", bundleId = aplicativo,
                data = new[] { new { lastTransactions = new[] { new { status = RevogadaApple ? 5 : 1, signedTransactionInfo = $"a.{payload}.b" } } } }
            });
        }

        private static HttpResponseMessage Json(object data) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(data) };
    }
}
