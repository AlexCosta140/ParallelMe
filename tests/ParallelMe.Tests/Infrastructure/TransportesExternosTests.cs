using System.Net;
using System.Security.Cryptography;
using System.Text;
using Azure.Core;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.Armazenamento;
using ParallelMe.Infrastructure.Repositories.Notificacoes;

namespace ParallelMe.Tests.Infrastructure;

public sealed class TransportesExternosTests
{
    [Theory]
    [InlineData(200, "{}", ResultadoPush.Enviado)]
    [InlineData(404, """{"error":{"details":[{"errorCode":"UNREGISTERED"}]}}""", ResultadoPush.TokenInvalido)]
    [InlineData(404, """{"error":{"details":[null,{"errorCode":404}]}}""", ResultadoPush.Falha)]
    [InlineData(404, "<html>Proxy indisponível</html>", ResultadoPush.Falha)]
    [InlineData(404, "", ResultadoPush.Falha)]
    [InlineData(429, "{}", ResultadoPush.TentarNovamente)]
    [InlineData(503, "{}", ResultadoPush.TentarNovamente)]
    public async Task PushClassificaRespostaSemInvalidarDispositivoPorErroGenerico(int status, string corpo,
        ResultadoPush esperado)
    {
        using var chave = RSA.Create(2048);
        var config = Configurar(new()
        {
            ["Push:Projeto"] = "parallelme-teste",
            ["Push:EmailContaServico"] = "servico@parallelme.local",
            ["Push:ChavePrivadaPem"] = chave.ExportPkcs8PrivateKeyPem()
        });
        var chamadasOAuth = 0;
        var chamadasPush = 0;
        using var http = new HttpClient(new TransporteTeste(async (pedido, ct) =>
        {
            if (pedido.RequestUri?.Host == "oauth2.googleapis.com")
            {
                chamadasOAuth++;
                Assert.Equal(HttpMethod.Post, pedido.Method);
                return Json(200, """{"access_token":"homologacao","expires_in":3600}""");
            }

            chamadasPush++;
            Assert.Equal("https://fcm.googleapis.com/v1/projects/parallelme-teste/messages:send", pedido.RequestUri?.AbsoluteUri);
            Assert.Equal("homologacao", pedido.Headers.Authorization?.Parameter);
            Assert.Contains("notificacaoId", await pedido.Content!.ReadAsStringAsync(ct));
            return Json(status, corpo);
        }));

        var transporte = new TransportePushFcm(http, config);
        Assert.Equal(esperado, await transporte.EnviarAsync("dispositivo-teste", Guid.NewGuid(), default));
        Assert.Equal(esperado, await transporte.EnviarAsync("dispositivo-teste", Guid.NewGuid(), default));
        Assert.Equal(1, chamadasOAuth);
        Assert.Equal(2, chamadasPush);
    }

    [Fact]
    public async Task BlobPrivadoReutilizaObjetoIdenticoEExclusaoPodeSerRepetida()
    {
        var chave = Guid.NewGuid();
        var bytes = new byte[] { 1, 2, 3 };
        var respostas = new Queue<HttpResponseMessage>([
            new(HttpStatusCode.PreconditionFailed),
            new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) },
            new(HttpStatusCode.Accepted),
            new(HttpStatusCode.NotFound)
        ]);
        List<HttpMethod> metodos = [];
        using var http = new HttpClient(new TransporteTeste((pedido, _) =>
        {
            metodos.Add(pedido.Method);
            Assert.Equal($"https://parallelmeteste.blob.core.windows.net/privado/{chave:N}", pedido.RequestUri?.AbsoluteUri);
            Assert.Equal("Bearer", pedido.Headers.Authorization?.Scheme);
            Assert.Equal("homologacao", pedido.Headers.Authorization?.Parameter);
            if (pedido.Method == HttpMethod.Put)
                Assert.Contains(pedido.Headers.IfNoneMatch, tag => tag.Tag == "*");
            return Task.FromResult(respostas.Dequeue());
        }));

        var armazenamento = new AzureBlobPrivado(http, new CredencialTeste(),
            Configurar(new() { ["Armazenamento:Nuvem:ContainerUrl"] = "https://parallelmeteste.blob.core.windows.net/privado" }));
        await armazenamento.GravarAsync(chave, bytes, default);
        await armazenamento.ExcluirAsync(chave, default);
        await armazenamento.ExcluirAsync(chave, default);
        Assert.Equal(new[] { HttpMethod.Put, HttpMethod.Get, HttpMethod.Delete, HttpMethod.Delete }, metodos);
        Assert.Empty(respostas);
    }

    [Fact]
    public async Task BlobPrivadoRejeitaColisaoComConteudoDiferente()
    {
        using var http = new HttpClient(new TransporteTeste((pedido, _) => Task.FromResult(
            pedido.Method == HttpMethod.Put
                ? new HttpResponseMessage(HttpStatusCode.PreconditionFailed)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([3]) })));
        var armazenamento = new AzureBlobPrivado(http, new CredencialTeste(),
            Configurar(new() { ["Armazenamento:Nuvem:ContainerUrl"] = "https://parallelmeteste.blob.core.windows.net/privado" }));

        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => armazenamento.GravarAsync(Guid.NewGuid(), [1], default));
    }

    private static IConfiguration Configurar(Dictionary<string, string?> valores) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

    private static HttpResponseMessage Json(int status, string corpo) => new((HttpStatusCode)status)
    {
        Content = new StringContent(corpo, Encoding.UTF8, "application/json")
    };

    private sealed class TransporteTeste(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> enviar)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            enviar(request, cancellationToken);
    }

    private sealed class CredencialTeste : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("homologacao", DateTimeOffset.UtcNow.AddMinutes(5));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }
}
