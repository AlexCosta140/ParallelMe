using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Seguranca;

public class VerificadorSenhaComprometidaTests
{
    private const string Senha = "Exemplo de teste 7!";
    private static string Hash => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Senha)));

    [Theory]
    [InlineData(1, ResultadoVerificacaoSenha.Comprometida)]
    [InlineData(0, ResultadoVerificacaoSenha.NaoEncontrada)]
    public async Task ConsultaPrefixoEPadding(int quantidade, ResultadoVerificacaoSenha esperado)
    {
        using var http = new HttpClient(new Handler((req, ct) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("https://api.pwnedpasswords.com/range/" + Hash[..5], req.RequestUri!.AbsoluteUri);
            Assert.Equal("true", Assert.Single(req.Headers.GetValues("Add-Padding")));
            return Task.FromResult(Resposta(HttpStatusCode.OK, Hash[5..] + ":" + quantidade));
        }));
        Assert.Equal(esperado, await Criar(http).VerificarAsync(Senha, 3));
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalido")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:-1")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA:abc")]
    public async Task RespostaInvalida(string corpo)
    {
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(Resposta(HttpStatusCode.OK, corpo))));
        Assert.Equal(ResultadoVerificacaoSenha.Indisponivel, await Criar(http).VerificarAsync(Senha, 3));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.PartialContent)]
    public async Task StatusInvalido(HttpStatusCode status)
    {
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(Resposta(status, Hash[5..] + ":0"))));
        Assert.Equal(ResultadoVerificacaoSenha.Indisponivel, await Criar(http).VerificarAsync(Senha, 3));
    }

    [Fact]
    public async Task FalhaConexao()
    {
        using var http = new HttpClient(new Handler((_, _) => throw new HttpRequestException("Falha simulada")));
        Assert.Equal(ResultadoVerificacaoSenha.Indisponivel, await Criar(http).VerificarAsync(Senha, 3));
    }

    [Fact]
    public async Task Timeout()
    {
        using var http = new HttpClient(new Handler(async (_, ct) =>
        {
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, ct);
            return Resposta(HttpStatusCode.OK, Hash[5..] + ":0");
        })) { Timeout = TimeSpan.FromSeconds(10) };
        Assert.Equal(ResultadoVerificacaoSenha.Indisponivel, await Criar(http).VerificarAsync(Senha, 1));
    }

    [Fact]
    public async Task CancelamentoClienteNaoDeveSerConvertidoEmIndisponibilidade()
    {
        using var cts = new CancellationTokenSource();
        using var http = new HttpClient(new Handler((_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Resposta(HttpStatusCode.OK, ""));
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar(http).VerificarAsync(Senha, 3, cts.Token));
    }

    private static VerificadorSenhaComprometida Criar(HttpClient http) => new(http, NullLogger<VerificadorSenhaComprometida>.Instance);
    private static HttpResponseMessage Resposta(HttpStatusCode status, string corpo) => new(status) { Content = new StringContent(corpo) };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> executar) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => executar(request, cancellationToken);
    }
}
