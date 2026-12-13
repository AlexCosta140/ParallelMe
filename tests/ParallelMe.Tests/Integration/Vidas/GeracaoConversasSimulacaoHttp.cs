using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed partial class GeracaoConversasSqlIntegrationTests
{
    private static async Task ValidarSimulacaoHttpAsync(string conexao, Guid usuario, Guid vida, Guid conversa)
    {
        var caminho = $"/api/vidas/{vida}/conversas/{conversa}/mensagens";
        using var fabrica = new ApiSimulada(conexao, usuario, falhar: false);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var dados = new EnviarMensagemConversaRequest { OperacaoId = Guid.NewGuid(), Mensagem = "Pedido de teste" };

        using var resposta = await cliente.PostAsJsonAsync(caminho, dados);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var gerada = await resposta.Content.ReadFromJsonAsync<RespostaGeradaConversa>();
        Assert.Equal("Resposta simulada localmente pelo ParallelMe.", gerada?.Conteudo);

        using var repetida = await cliente.PostAsJsonAsync(caminho, dados);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.Equal(gerada, await repetida.Content.ReadFromJsonAsync<RespostaGeradaConversa>());

        using var fabricaComFalha = new ApiSimulada(conexao, usuario, falhar: true);
        using var clienteComFalha = fabricaComFalha.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var falha = await clienteComFalha.PostAsJsonAsync(caminho,
            new EnviarMensagemConversaRequest { OperacaoId = Guid.NewGuid(), Mensagem = "Teste de devolução de créditos" });
        Assert.Equal(HttpStatusCode.BadGateway, falha.StatusCode);
    }

    private static async Task ValidarSugestaoVidaHttpAsync(string conexao, Guid usuario, Guid outro)
    {
        const string rota = "/api/vidas/sugestoes-ia";
        using var simulado = new ApiSimulada(conexao, usuario, falhar: false);
        using var cliente = simulado.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var dados = new { operacaoId = Guid.NewGuid(), cenario = "Uma cidade costeira fictícia." };
        var recurso = $"{rota}/{dados.operacaoId:D}";

        using var resposta = await cliente.PostAsJsonAsync(rota, dados);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var proposta = await resposta.Content.ReadFromJsonAsync<ParallelMe.Infrastructure.Repositories.IA.SugestaoVida>();
        Assert.NotNull(proposta);
        Assert.Equal("Vida de teste local", proposta.Nome);
        Assert.True(proposta.Ficticia);
        using var repetida = await cliente.PostAsJsonAsync(rota, dados);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.Equal(proposta, await repetida.Content.ReadFromJsonAsync<ParallelMe.Infrastructure.Repositories.IA.SugestaoVida>());

        using var semAcesso = new ApiSimulada(conexao, outro, falhar: false);
        using var clienteOutro = semAcesso.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var inacessivel = await clienteOutro.GetAsync(recurso);
        Assert.Equal(HttpStatusCode.NotFound, inacessivel.StatusCode);

        using var descarte = await cliente.DeleteAsync(recurso);
        Assert.Equal(HttpStatusCode.NoContent, descarte.StatusCode);
        var descartada = await cliente.GetFromJsonAsync<ParallelMe.Infrastructure.Repositories.IA.SugestaoVida>(recurso);
        Assert.Equal("DESCARTADA", descartada?.Estado);
        Assert.Null(descartada?.Nome);

        using var comFalha = new ApiSimulada(conexao, usuario, falhar: true);
        using var clienteFalha = comFalha.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var falha = await clienteFalha.PostAsJsonAsync(rota, new { operacaoId = Guid.NewGuid(), dados.cenario });
        Assert.Equal(HttpStatusCode.BadGateway, falha.StatusCode);
    }

    private sealed class ApiSimulada(string conexao, Guid usuario, bool falhar) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ParallelMe"] = conexao,
                ["IA:SimulacaoLocal:Habilitada"] = "true",
                ["IA:SimulacaoLocal:AtrasoSegundos"] = "0",
                ["IA:SimulacaoLocal:Falhar"] = falhar.ToString(),
                ["OpenAI:ApiKey"] = "",
                ["ConfirmacaoEmail:Smtp:Host"] = "",
                ["Jwt:Issuer"] = "ParallelMe.Tests",
                ["Jwt:Audience"] = "ParallelMe.Tests",
                ["Jwt:SecretKey"] = Convert.ToBase64String(Enumerable.Range(0, 64).Select(i => (byte)i).ToArray())
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ParallelMeDbContext>();
                services.AddScoped(_ => new ParallelMeDbContext(
                    new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options));
                services.AddSingleton(new UsuarioSimulacao(usuario));
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "SimulacaoTeste";
                    options.DefaultChallengeScheme = "SimulacaoTeste";
                }).AddScheme<AuthenticationSchemeOptions, AutenticacaoSimulacao>("SimulacaoTeste", _ => { });
            });
        }
    }

    private sealed record UsuarioSimulacao(Guid Id);

    private sealed class AutenticacaoSimulacao(IOptionsMonitor<AuthenticationSchemeOptions> opcoes,
        ILoggerFactory logger, UrlEncoder encoder, UsuarioSimulacao usuario)
        : AuthenticationHandler<AuthenticationSchemeOptions>(opcoes, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identidade = new ClaimsIdentity(
                [new("sub", usuario.Id.ToString()), new("pwd_change_only", "false")], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidade), Scheme.Name)));
        }
    }
}
