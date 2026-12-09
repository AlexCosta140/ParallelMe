using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Tests.Integration.Usuarios;

public class CadastroUsuarioHttpIntegrationTests
{
    
    [Fact]
    public async Task Cadastro_AposCincoRequisicoes_DeveBloquearSextaCom429()
    {
        await using var factory = new ApiParallelMeFactory();

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

        var statusCodes = new List<HttpStatusCode>();

        for (var i = 1; i <= 6; i++)
        {
            var resposta = await client.PostAsJsonAsync(
                "/api/usuarios/cadastro",
                CriarRequest($"usuario{i}@example.com"));

            statusCodes.Add(resposta.StatusCode);
        }

        Assert.All(
            statusCodes.Take(5),
            status => Assert.Equal(
                HttpStatusCode.Accepted,
                status));

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            statusCodes[5]);
    }

    
    [Fact]
    public async Task Cadastro_ComEmailNovoOuExistente_DeveRetornarMesmaRespostaHttp()
    {
        await using var factory = new ApiParallelMeFactory();

        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

        // Simula o cadastro de um e-mail novo.
        var respostaCadastroNovo = await client.PostAsJsonAsync(
            "/api/usuarios/cadastro",
            CriarRequest("novo@example.com"));

        // Simula uma tentativa com e-mail já cadastrado.
        var respostaEmailExistente = await client.PostAsJsonAsync(
            "/api/usuarios/cadastro",
            CriarRequest("existente@example.com"));

        Assert.Equal(
            HttpStatusCode.Accepted,
            respostaCadastroNovo.StatusCode);

        Assert.Equal(
            HttpStatusCode.Accepted,
            respostaEmailExistente.StatusCode);

        var conteudoCadastroNovo =
            await respostaCadastroNovo.Content
                .ReadFromJsonAsync<CadastrarUsuarioResponse>();

        var conteudoEmailExistente =
            await respostaEmailExistente.Content
                .ReadFromJsonAsync<CadastrarUsuarioResponse>();

        Assert.NotNull(conteudoCadastroNovo);
        Assert.NotNull(conteudoEmailExistente);

        Assert.Equal(
            CadastrarUsuarioResponse.MensagemPadrao,
            conteudoCadastroNovo.Mensagem);

        Assert.Equal(
            conteudoCadastroNovo.Mensagem,
            conteudoEmailExistente.Mensagem);
    }

    [Theory]
    [InlineData("indisponivel@example.com")]
    [InlineData("parametro@example.com")]
    public async Task Cadastro_VerificadorIndisponivel_DeveRetornar503(string email)
    {
        await using var factory = new ApiParallelMeFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost") });
        using var resposta = await client.PostAsJsonAsync("/api/usuarios/cadastro", CriarRequest(email));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        var problema = await resposta.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>();
        Assert.NotNull(problema);
        Assert.Equal(503, problema.Status);
        Assert.Equal("Não foi possível concluir a operação neste momento.", problema.Detail);
    }

    private static CadastrarUsuarioRequest CriarRequest(string email)
    {
        return new CadastrarUsuarioRequest(
            Nome: "João",
            Sobrenome: "Silva",
            Email: email,
            DataNascimento: new DateOnly(1990, 5, 10),
            Senha: "SenhaForte123!",
            PoliticasAceitas: [Guid.NewGuid()],
            Origem: "WEB",
            VersaoAplicativo: "1.0.0");
    }

    private sealed class ApiParallelMeFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((context, configuration) =>
            {
                var configuracoes = new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ParallelMe"] =
                        "Server=localhost;Database=ParallelMe_Test;" +
                        "Trusted_Connection=True;TrustServerCertificate=True;",

                    ["Jwt:Issuer"] = "ParallelMe.Api",
                    ["Jwt:Audience"] = "ParallelMe.App",
                    ["Jwt:AccessTokenMinutes"] = "15",

                    ["Jwt:SecretKey"] = Convert.ToBase64String(
                        Enumerable.Range(0, 64)
                            .Select(valor => (byte)valor)
                            .ToArray())
                };

                configuration.AddInMemoryCollection(configuracoes);
            });

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICadastroUsuarioService>();

                services.AddSingleton<ICadastroUsuarioService>(
                    new CadastroUsuarioServiceHttpFake());
            });
        }
    }

    private sealed class CadastroUsuarioServiceHttpFake
        : ICadastroUsuarioService
    {
        public Task<CadastrarUsuarioResponse> CadastrarAsync(
            CadastrarUsuarioRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request.Email == "parametro@example.com")
                throw new ParametroSistemaIndisponivelException("Falha simulada.");
            if (request.Email == "indisponivel@example.com")
                throw new VerificacaoSenhaIndisponivelException();

            if (string.Equals(
                request.Email,
                "existente@example.com",
                StringComparison.OrdinalIgnoreCase))
            {
                throw new EmailJaCadastradoException();
            }

            return Task.FromResult(
                new CadastrarUsuarioResponse(
                    CadastrarUsuarioResponse.MensagemPadrao));
        }
    }
    
    
}