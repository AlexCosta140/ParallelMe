using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using Microsoft.AspNetCore.Authentication.JwtBearer;


namespace ParallelMe.Tests.Integration.Seguranca;

public class AutenticacaoHttpIntegrationTests
{
    private const string Issuer = "ParallelMe.Api";
    private const string Audience = "ParallelMe.App";

    private static readonly byte[] SecretKey =
        Enumerable.Range(0, 64)
            .Select(valor => (byte)valor)
            .ToArray();

    [Fact]
    public async Task Login_AposDezRequisicoes_DeveBloquearDecimaPrimeiraCom429()
    {
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(service);

        using var client = CriarClient(factory);

        var statusCodes = new List<HttpStatusCode>();

        for (var i = 1; i <= 11; i++)
        {
            var resposta = await client.PostAsJsonAsync(
                "/api/autenticacao/login",
                new AutenticarUsuarioRequest(
                    $"invalido{i}@example.com",
                    "SenhaIncorreta123!"));

            statusCodes.Add(resposta.StatusCode);
        }

        Assert.All(
            statusCodes.Take(10),
            status => Assert.Equal(
                HttpStatusCode.Unauthorized,
                status));

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            statusCodes[10]);
    }

    [Fact]
    public async Task Login_ComCredenciaisValidas_DeveRetornar200EHeadersDeSeguranca()
    {
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(service);

        using var client = CriarClient(factory);

        var resposta = await client.PostAsJsonAsync(
            "/api/autenticacao/login",
            new AutenticarUsuarioRequest(
                "valido@example.com",
                "SenhaForte123!"));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        var conteudo = await resposta.Content
            .ReadFromJsonAsync<AutenticarUsuarioResponse>();

        Assert.NotNull(conteudo);
        Assert.True(conteudo.Sucesso);
        Assert.Equal("access-token-teste", conteudo.AccessToken);

        VerificarHeadersDeSeguranca(resposta);

        Assert.Equal(
            "ParallelMe-IntegrationTests/1.0",
            service.UserAgentRecebido);
    }

    [Fact]
    public async Task Login_ComCredenciaisInvalidas_DeveRetornar401EHeadersDeSeguranca()
    {
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(service);

        using var client = CriarClient(factory);

        var resposta = await client.PostAsJsonAsync(
            "/api/autenticacao/login",
            new AutenticarUsuarioRequest(
                "invalido@example.com",
                "SenhaIncorreta123!"));

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            resposta.StatusCode);

        var conteudo = await resposta.Content
            .ReadFromJsonAsync<AutenticarUsuarioResponse>();

        Assert.NotNull(conteudo);
        Assert.False(conteudo.Sucesso);
        Assert.Equal("AUTENTICACAO_INVALIDA", conteudo.Codigo);

        VerificarHeadersDeSeguranca(resposta);
    }

    [Fact]
    public async Task Renovar_ComTokenValido_DeveRetornar200EHeadersDeSeguranca()
    {
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(service);

        using var client = CriarClient(factory);

        var resposta = await client.PostAsJsonAsync(
            "/api/autenticacao/renovar",
            new RenovarTokenRequest("refresh-valido"));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        var conteudo = await resposta.Content
            .ReadFromJsonAsync<RenovarTokenResponse>();

        Assert.NotNull(conteudo);
        Assert.True(conteudo.Sucesso);
        Assert.Equal("access-token-renovado-teste", conteudo.AccessToken);

        VerificarHeadersDeSeguranca(resposta);
    }

    [Fact]
    public async Task Renovar_ComTokenInvalido_DeveRetornar401EHeadersDeSeguranca()
    {
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(service);

        using var client = CriarClient(factory);

        var resposta = await client.PostAsJsonAsync(
            "/api/autenticacao/renovar",
            new RenovarTokenRequest("refresh-invalido"));

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            resposta.StatusCode);

        var conteudo = await resposta.Content
            .ReadFromJsonAsync<RenovarTokenResponse>();

        Assert.NotNull(conteudo);
        Assert.False(conteudo.Sucesso);
        Assert.Equal("TOKEN_INVALIDO", conteudo.Codigo);

        VerificarHeadersDeSeguranca(resposta);
    }

    [Theory]
    [InlineData("/api/comercial/assinatura")]
    [InlineData("/api/comercial/creditos/saldo")]
    [InlineData("/api/comercial/creditos/consumo")]
    [InlineData("/api/comercial/armazenamento/cota")]
    [InlineData("/api/comercial/pagamentos")]
    [InlineData("/api/comercial/pagamentos/00000000-0000-0000-0000-000000000001")]
    public async Task ConsultasComerciaisPrivadasExigemAutenticacao(string rota)
    {
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake());
        using var client = CriarClient(factory);
        var resposta = await client.GetAsync(rota);
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_SemToken_DeveRetornar401()
    {
        await using var factory = new ApiParallelMeFactory(
            new AutenticacaoServiceHttpFake());

        using var client = CriarClient(factory);

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComTokenValidoESessaoAtiva_DeveRetornar200()
    {
        var usuario = CriarUsuario(confirmarEmail: true);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComSessaoInexistente_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao: null);

        using var client = CriarClient(factory);

        var sessaoId = Guid.NewGuid();

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComUsuarioSemEmailConfirmado_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: false);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }
    
        
    [Fact]
    public async Task Autorizacao_ComAssinaturaInvalida_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        var chaveInvalida = Enumerable.Range(1, 64)
            .Select(valor => (byte)valor)
            .ToArray();

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    chaveAssinatura: chaveInvalida));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    
    [Fact]
    public async Task Autorizacao_ComTokenExpirado_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    expiraEm: DateTime.UtcNow.AddMinutes(-10),
                    validoAPartirDe: DateTime.UtcNow.AddMinutes(-15)));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }


    [Fact]
    public async Task Autorizacao_ComEmissorIncorreto_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    emissor: "Emissor.Incorreto"));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComPublicoIncorreto_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    publico: "Publico.Incorreto"));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }
    
    
    [Fact]
    public async Task Autorizacao_QuandoConsultaUsuarioFalhar_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao,
            simularIndisponibilidadeUsuario: true);

        using var client = factory.CreateClient();

        var token = CriarToken(
            usuario.UsuarioId,
            sessao.SessaoId);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                token);

        var response = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(
            System.Net.HttpStatusCode.Unauthorized,
            response.StatusCode);
    }
        
        
    [Fact]
    public async Task Autorizacao_ComSessaoEncerrada_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        sessao.Encerrar("TESTE");

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }
    
    
    private static Usuario CriarUsuarioComStatus(
        StatusContaEnum statusConta)
    {
        var usuario = CriarUsuario(confirmarEmail: true);

        typeof(Usuario)
            .GetProperty(nameof(Usuario.StatusConta))!
            .SetValue(usuario, statusConta);

        return usuario;
    }

        
        
    [Fact]
    public async Task Autorizacao_ComContaSuspensa_DeveRetornar401()
    {
        var usuario = CriarUsuarioComStatus(
            StatusContaEnum.Suspensa);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComContaBloqueada_DeveRetornar401()
    {
        var usuario = CriarUsuarioComStatus(
            StatusContaEnum.Bloqueada);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComContaEncerrada_DeveRetornar401()
    {
        var usuario = CriarUsuarioComStatus(
            StatusContaEnum.Encerrada);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }



    [Fact]
    public async Task Autorizacao_ComSessaoExpirada_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessaoExpirada(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_ComSessaoDeOutroUsuario_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);

        var outroUsuarioId = Guid.NewGuid();

        var sessao = CriarSessao(outroUsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }
    


    [Fact]
    public async Task Autorizacao_ComTrocaSenhaObrigatoria_DevePermitirSomentePoliticaEspecifica()
    {
        var usuario = CriarUsuario(confirmarEmail: true, exigeTrocaSenha: true);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    exigeTrocaSenha: true));

        var respostaTrocaSenha = await client.GetAsync(
            "/api/testes-autorizacao/troca-senha");

        var respostaProtegido = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        var respostaFallback = await client.GetAsync(
            "/api/testes-autorizacao/fallback");

        Assert.Equal(HttpStatusCode.OK, respostaTrocaSenha.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, respostaProtegido.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, respostaFallback.StatusCode);
    }

    [Fact]
    public async Task Autorizacao_SemTrocaSenhaObrigatoria_DevePermitirPoliticasNormais()
    {
        var usuario = CriarUsuario(confirmarEmail: true);

        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao);

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    exigeTrocaSenha: false));

        var respostaProtegido = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        var respostaFallback = await client.GetAsync(
            "/api/testes-autorizacao/fallback");

        var respostaTrocaSenha = await client.GetAsync(
            "/api/testes-autorizacao/troca-senha");

        Assert.Equal(HttpStatusCode.OK, respostaProtegido.StatusCode);
        Assert.Equal(HttpStatusCode.OK, respostaFallback.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, respostaTrocaSenha.StatusCode);
    }
    
    
    [Fact]
    public async Task Autorizacao_QuandoBancoDeDadosEstiverIndisponivel_DeveRetornar401()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        await using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao,
            simularIndisponibilidade: true);

        using var client = factory.CreateClient();

        var token = CriarToken(
            usuario.UsuarioId,
            sessao.SessaoId);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                token);

        var response = await client.GetAsync(
            "/api/testes-autorizacao/protegido");

        Assert.Equal(
            System.Net.HttpStatusCode.Unauthorized,
            response.StatusCode);
    }
    

    
    [Fact]
    public async Task Autorizacao_QuandoRequisicaoForCancelada_DevePropagarCancelamento()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);

        var consultaSessaoIniciada =
            new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

        using var factory = CriarFactoryAutorizacao(
            usuario,
            sessao,
            simularCancelamento: true,
            consultaSessaoIniciada: consultaSessaoIniciada);

        using var client = factory.CreateClient();

        var token = CriarToken(
            usuario.UsuarioId,
            sessao.SessaoId);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                token);

        using var cancellationTokenSource =
            new CancellationTokenSource();

        var requisicao = client.GetAsync(
            "/api/testes-autorizacao/protegido",
            cancellationTokenSource.Token);

        // Aguarda atÃ© a validaÃ§Ã£o da sessÃ£o comeÃ§ar.
        await consultaSessaoIniciada.Task.WaitAsync(
            TimeSpan.FromSeconds(5));

        // Cancela efetivamente a requisiÃ§Ã£o HTTP.
        cancellationTokenSource.Cancel();

        // Confirma que o cancelamento foi propagado.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await requisicao);
    }

    
        
    [Fact]
    public async Task Logout_ComTokenValido_DeveEncerrarSomenteSessaoAtual()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(
            service,
            new AutenticacaoRepositoryHttpFake(sessao),
            new UsuarioRepositoryHttpFake(usuario));

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.PostAsync(
            "/api/autenticacao/logout",
            content: null);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        Assert.Equal(usuario.UsuarioId, service.UsuarioIdSessaoEncerrada);
        Assert.Equal(sessao.SessaoId, service.SessaoIdEncerrada);
        Assert.Equal(1, service.QuantidadeLogouts);
        Assert.Equal(0, service.QuantidadeLogoutsTodos);

        VerificarHeadersDeSeguranca(resposta);
    }

    [Fact]
    public async Task LogoutTodos_ComTokenValido_DeveEncerrarTodasSessoes()
    {
        var usuario = CriarUsuario(confirmarEmail: true);
        var sessao = CriarSessao(usuario.UsuarioId);
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(
            service,
            new AutenticacaoRepositoryHttpFake(sessao),
            new UsuarioRepositoryHttpFake(usuario));

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(usuario.UsuarioId, sessao.SessaoId));

        var resposta = await client.PostAsync(
            "/api/autenticacao/logout-todos",
            content: null);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        Assert.Equal(
            usuario.UsuarioId,
            service.UsuarioIdTodasSessoesEncerradas);

        Assert.Equal(1, service.QuantidadeLogoutsTodos);
        Assert.Equal(0, service.QuantidadeLogouts);

        VerificarHeadersDeSeguranca(resposta);
    }

    [Fact]
    public async Task Logout_SemToken_DeveRetornar401()
    {
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(service);

        using var client = CriarClient(factory);

        var resposta = await client.PostAsync(
            "/api/autenticacao/logout",
            content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);

        Assert.Equal(0, service.QuantidadeLogouts);
    }

    [Fact]
    public async Task Logout_ComTrocaSenhaObrigatoria_DevePermitirEncerrarSessao()
    {
        var usuario = CriarUsuario(confirmarEmail: true, exigeTrocaSenha: true);
        var sessao = CriarSessao(usuario.UsuarioId);
        var service = new AutenticacaoServiceHttpFake();

        await using var factory = new ApiParallelMeFactory(
            service,
            new AutenticacaoRepositoryHttpFake(sessao),
            new UsuarioRepositoryHttpFake(usuario));

        using var client = CriarClient(factory);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                CriarToken(
                    usuario.UsuarioId,
                    sessao.SessaoId,
                    exigeTrocaSenha: true));

        var resposta = await client.PostAsync(
            "/api/autenticacao/logout",
            content: null);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        Assert.Equal(usuario.UsuarioId, service.UsuarioIdSessaoEncerrada);
        Assert.Equal(sessao.SessaoId, service.SessaoIdEncerrada);
        Assert.Equal(1, service.QuantidadeLogouts);
    }

    
    
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Autorizacao_ComFlagDesatualizada_DeveRetornar401(
        bool flagToken, bool flagCredencial)
    {
        var usuario = CriarUsuario(true, flagCredencial);
        var sessao = CriarSessao(usuario.UsuarioId);
        await using var factory = CriarFactoryAutorizacao(usuario, sessao);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            CriarToken(usuario.UsuarioId, sessao.SessaoId, exigeTrocaSenha: flagToken));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/testes-autorizacao/protegido")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/testes-autorizacao/troca-senha")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsync("/api/autenticacao/logout", null)).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Autorizacao_ComClaimInvalida_DeveRetornar401(int caso)
    {
        var usuario = CriarUsuario(true);
        var sessao = CriarSessao(usuario.UsuarioId);
        string[] valores = caso switch
        {
            0 => Array.Empty<string>(),
            1 => new[] { "invalido" },
            2 => new[] { "false", "true" },
            _ => new[] { "false", "false" }
        };
        await using var factory = CriarFactoryAutorizacao(usuario, sessao);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            CriarToken(usuario.UsuarioId, sessao.SessaoId, claimsTrocaSenha: valores));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/testes-autorizacao/protegido")).StatusCode);
    }

    [Fact]
    public async Task Autorizacao_SemCredencial_DeveRetornar401()
    {
        var usuario = CriarUsuario(true);
        typeof(Usuario).GetProperty(nameof(Usuario.Credencial))!.SetValue(usuario, null);
        var sessao = CriarSessao(usuario.UsuarioId);
        await using var factory = CriarFactoryAutorizacao(usuario, sessao);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            CriarToken(usuario.UsuarioId, sessao.SessaoId));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/testes-autorizacao/protegido")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Perfil_SemToken_Retorna401(bool put)
    {
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake());
        using var client = CriarClient(factory);
        using var resposta = put ? await client.PutAsJsonAsync("/api/usuarios/me", new AtualizarPerfilUsuarioRequest("Nome", "Teste", new DateOnly(1990,1,1))) : await client.GetAsync("/api/usuarios/me");
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Perfil_TrocaObrigatoria_Retorna403(bool put)
    {
        var u = CriarUsuario(true, true); var sessao = CriarSessao(u.UsuarioId);
        await using var factory = CriarFactoryAutorizacao(u, sessao);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId, true));
        using var resposta = put ? await client.PutAsJsonAsync("/api/usuarios/me", new AtualizarPerfilUsuarioRequest("Nome", "Teste", u.DataNascimento)) : await client.GetAsync("/api/usuarios/me");
        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
    }

    [Fact]
    public async Task Perfil_Get_RetornaSomenteDadosPermitidos()
    {
        var u = CriarUsuario(true); var sessao = CriarSessao(u.UsuarioId);
        await using var factory = CriarFactoryAutorizacao(u, sessao);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId));
        using var resposta = await client.GetAsync("/api/usuarios/me");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.True(resposta.Headers.CacheControl?.NoStore == true);
        using var json = System.Text.Json.JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        Assert.Equal(u.UsuarioId, json.RootElement.GetProperty("usuarioId").GetGuid());
        Assert.Equal(new[] { "dataCriacao", "dataNascimento", "email", "emailConfirmado", "fotoPerfilUrl", "nome", "sobrenome", "usuarioId" }, json.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [InlineData("  Novo  ", 204)]
    [InlineData("", 400)]
    public async Task Perfil_Put_ValidaDados(string nome, int status)
    {
        var u = CriarUsuario(true); var sessao = CriarSessao(u.UsuarioId);
        var repo = new UsuarioRepositoryHttpFake(u);
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(), new AutenticacaoRepositoryHttpFake(sessao), repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId));
        using var resposta = await client.PutAsJsonAsync("/api/usuarios/me", new { nome, sobrenome = "Teste", dataNascimento = u.DataNascimento, usuarioId = Guid.NewGuid(), email = "outro@example.com" });
        Assert.Equal(status, (int)resposta.StatusCode);
        if (status == 204) { Assert.Equal("Novo", repo.PerfilAtualizado?.Nome); Assert.Equal(u.UsuarioId, repo.IdAtualizado); }
        else Assert.Null(repo.PerfilAtualizado);
    }

    private const string RotaPreferencias = "/api/usuarios/me/preferencias";
    private static object CorpoPreferencias(string tema = "ESCURO") => new
    {
        temaAplicativo = tema, idioma = "pt-BR", fusoHorarioAutomatico = true,
        fusoHorarioId = "America/Sao_Paulo", formatoData = "DD/MM/YYYY", formatoRelogio = 24,
        altoContraste = false, movimentoReduzido = false, escalaTexto = 1.00m,
        leitorTelaAprimorado = false, usuarioId = Guid.NewGuid()
    };
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Preferencias_SemToken(bool put)
    {
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake());
        using var client = CriarClient(factory);
        using var r = put ? await client.PutAsJsonAsync(RotaPreferencias, CorpoPreferencias()) : await client.GetAsync(RotaPreferencias);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Preferencias_TrocaObrigatoria(bool put)
    {
        var u = CriarUsuario(true,true); var sessao = CriarSessao(u.UsuarioId);
        await using var factory = CriarFactoryAutorizacao(u,sessao);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", CriarToken(u.UsuarioId,sessao.SessaoId,true));
        using var r = put ? await client.PutAsJsonAsync(RotaPreferencias, CorpoPreferencias()) : await client.GetAsync(RotaPreferencias);
        Assert.Equal(HttpStatusCode.Forbidden,r.StatusCode);
    }
    [Fact]
    public async Task Preferencias_GetPadrao()
    {
        var u = CriarUsuario(true); var sessao = CriarSessao(u.UsuarioId); var repo = new PreferenciasFake();
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r = await client.GetAsync(RotaPreferencias);
        Assert.Equal(HttpStatusCode.OK,r.StatusCode); Assert.True(r.Headers.CacheControl?.NoStore == true);
        Assert.Equal(PreferenciasUsuarioResponse.Padrao,await r.Content.ReadFromJsonAsync<PreferenciasUsuarioResponse>());
        Assert.Equal(u.UsuarioId,repo.Id);
    }
    [Theory]
    [InlineData("ESCURO",204)]
    [InlineData("INVALIDO",400)]
    public async Task Preferencias_Put(string tema,int status)
    {
        var u = CriarUsuario(true); var sessao = CriarSessao(u.UsuarioId); var repo = new PreferenciasFake();
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r = await client.PutAsJsonAsync(RotaPreferencias,CorpoPreferencias(tema));
        Assert.Equal(status,(int)r.StatusCode);
        if(status == 204) { Assert.Equal(u.UsuarioId,repo.Id); Assert.Equal(tema,repo.Dados!.TemaAplicativo); Assert.Null(repo.Dados.FusoHorarioId); }
        else Assert.Null(repo.Dados);
    }
    private const string RotaOnboarding = "/api/usuarios/me/onboarding";
    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public async Task Onboarding_Acesso(bool post,bool troca)
    {
        var u=CriarUsuario(true,troca); var sessao=CriarSessao(u.UsuarioId);
        var repo=new OnboardingFake();
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),onboardingRepository:repo);
        using var client=CriarClient(factory);
        if(troca) client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId,true));
        using var r=post ? await client.PostAsJsonAsync(RotaOnboarding+"/1/acao",new {acao="INICIAR"}) : await client.GetAsync(RotaOnboarding);
        Assert.Equal(troca?403:401,(int)r.StatusCode); Assert.Equal(Guid.Empty,repo.Id);
    }
    [Fact]
    public async Task Onboarding_Get()
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new OnboardingFake();
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),onboardingRepository:repo);
        using var client=CriarClient(factory);
        client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.GetAsync(RotaOnboarding); Assert.Equal(200,(int)r.StatusCode); Assert.True(r.Headers.CacheControl?.NoStore==true);
        var dados=await r.Content.ReadFromJsonAsync<OnboardingUsuarioResponse>(); Assert.NotNull(dados); Assert.True(dados.Concluido); Assert.Empty(dados.Etapas); Assert.Equal(u.UsuarioId,repo.Id);
    }
    [Theory]
    [InlineData("INICIAR",ResultadoAcaoOnboarding.Sucesso,204)]
    [InlineData("INVALIDA",ResultadoAcaoOnboarding.Sucesso,400)]
    [InlineData("REABRIR",ResultadoAcaoOnboarding.Sucesso,400)]
    [InlineData("INICIAR",ResultadoAcaoOnboarding.NaoEncontrado,404)]
    [InlineData("PULAR",ResultadoAcaoOnboarding.Conflito,409)]
    public async Task Onboarding_Post(string acao,ResultadoAcaoOnboarding resultado,int status)
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new OnboardingFake { Resultado=resultado };
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),onboardingRepository:repo);
        using var client=CriarClient(factory);
        client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.PostAsJsonAsync(RotaOnboarding+"/1/acao",new {acao,usuarioId=Guid.NewGuid()}); Assert.Equal(status,(int)r.StatusCode);
        Assert.Equal(status==400?Guid.Empty:u.UsuarioId,repo.Id);
    }
    private const string RotaCategorias = "/api/vidas/categorias";
    private sealed class CategoriaFake : ICategoriaVidaRepository
    {
        public Guid Usuario;
        public Guid Id = Guid.NewGuid();
        public CategoriaVidaRequest? Dados;
        public StatusOperacaoCategoria Status;
        public bool IdCriacaoNulo;
        public bool Indisponivel;
        public bool Inativas;
        public Task<IReadOnlyList<CategoriaVidaResponse>?> ListarAsync(Guid usuarioId, bool incluirInativas, CancellationToken ct = default)
        { Usuario=usuarioId; Inativas=incluirInativas; return Task.FromResult<IReadOnlyList<CategoriaVidaResponse>?>(Array.Empty<CategoriaVidaResponse>()); }
        public Task<CategoriaVidaResponse?> ObterAsync(Guid usuarioId, Guid id, CancellationToken ct = default)
        { Usuario=usuarioId; return Task.FromResult<CategoriaVidaResponse?>(id==Id ? new(Id,"Teste",null,null,null,0,false,true,DateTime.UtcNow,null) : null); }
        public Task<ResultadoCategoria> AplicarAsync(Guid usuarioId, Guid id, OperacaoCategoria op, CategoriaVidaRequest? dados, CancellationToken ct = default)
        { Usuario=usuarioId; Dados=dados; if(Indisponivel) throw new ParallelMe.Application.Exceptions.ParametroSistemaIndisponivelException("Teste"); return Task.FromResult(new ResultadoCategoria(Status,IdCriacaoNulo?(Guid?)null:Id)); }
    }
    [Theory]
    [InlineData(0,false)]
    [InlineData(0,true)]
    [InlineData(1,false)]
    [InlineData(1,true)]
    [InlineData(2,false)]
    [InlineData(2,true)]
    [InlineData(3,false)]
    [InlineData(3,true)]
    [InlineData(4,false)]
    [InlineData(4,true)]
    [InlineData(5,false)]
    [InlineData(5,true)]
    public async Task Categorias_Acesso(int op,bool troca)
    {
        var u=CriarUsuario(true,troca); var sessao=CriarSessao(u.UsuarioId); var repo=new CategoriaFake();
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:repo);
        using var client=CriarClient(factory);
        if(troca) client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId,true));
        var item=RotaCategorias+"/"+repo.Id;
        using var r=op switch {0=>await client.GetAsync(RotaCategorias),1=>await client.GetAsync(item),2=>await client.PostAsJsonAsync(RotaCategorias,new {nome="Teste"}),3=>await client.PutAsJsonAsync(item,new {nome="Teste"}),4=>await client.DeleteAsync(item),_=>await client.PostAsync(item+"/reativar",null)};
        Assert.Equal(troca?403:401,(int)r.StatusCode); Assert.Equal(Guid.Empty,repo.Usuario);
    }
    [Theory]
    [InlineData(StatusOperacaoCategoria.Sucesso,201,null)]
    [InlineData(StatusOperacaoCategoria.ConflitoNome,409,"CATEGORIA_NOME_DUPLICADO")]
    [InlineData(StatusOperacaoCategoria.LimiteAtingido,409,"CATEGORIA_LIMITE_ATINGIDO")]
    [InlineData(StatusOperacaoCategoria.NaoEncontrado,404,null)]
    public async Task Categorias_Post(StatusOperacaoCategoria status,int esperado,string? codigo)
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new CategoriaFake {Status=status};
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:repo);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.PostAsJsonAsync(RotaCategorias,new {nome="  Teste  ",cor="#abcdef",usuarioId=Guid.NewGuid()});
        Assert.Equal(esperado,(int)r.StatusCode); Assert.Equal(u.UsuarioId,repo.Usuario); Assert.Equal("Teste",repo.Dados!.Nome); Assert.Equal("#ABCDEF",repo.Dados.Cor);
        if(codigo!=null) { using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync()); Assert.Equal(codigo,j.RootElement.GetProperty("codigo").GetString()); }
        if(esperado==201) { Assert.NotNull(r.Headers.Location); Assert.EndsWith("/"+repo.Id,r.Headers.Location.ToString()); using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync()); Assert.Equal(repo.Id,j.RootElement.GetProperty("categoriaVidaId").GetGuid()); }
    }
    [Fact]
    public async Task Categorias_ConsultasEAlteracoes()
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new CategoriaFake();
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:repo);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        var item=RotaCategorias+"/"+repo.Id;
        using var lista=await client.GetAsync(RotaCategorias+"?incluirInativas=true"); Assert.Equal(200,(int)lista.StatusCode); Assert.True(repo.Inativas); Assert.True(lista.Headers.CacheControl?.NoStore==true);
        Assert.Equal(200,(int)(await client.GetAsync(item)).StatusCode); Assert.Equal(404,(int)(await client.GetAsync(RotaCategorias+"/"+Guid.NewGuid())).StatusCode);
        Assert.Equal(204,(int)(await client.PutAsJsonAsync(item,new {nome="Novo"})).StatusCode);
        Assert.Equal(204,(int)(await client.DeleteAsync(item)).StatusCode); Assert.Equal(204,(int)(await client.PostAsync(item+"/reativar",null)).StatusCode);
    }
    [Theory]
    [InlineData(false,400)]
    [InlineData(true,503)]
    public async Task Categorias_Erros(bool indisponivel,int esperado)
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new CategoriaFake {Indisponivel=indisponivel};
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:repo);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.PostAsJsonAsync(RotaCategorias,new {nome=indisponivel?"Teste":" "}); Assert.Equal(esperado,(int)r.StatusCode); Assert.Equal(indisponivel?u.UsuarioId:Guid.Empty,repo.Usuario);
    }

private sealed class VidaFake : IVidaRepository {
 public bool CapacidadeDisponivel=true;
 public VidaCapacidadeResponse? CapacidadeListagem;
 public StatusAtivacaoVida StatusAtivacao=StatusAtivacaoVida.Sucesso;
 public int ChamadasAtivacao;
 public int OperacaoAtivacao=-1;
 public Guid IdAtivacao;
 public byte[]? VersaoAtivacao;
 public Task<VidaCapacidadeResponse?> ObterCapacidadeAsync(Guid usuarioId,CancellationToken ct=default){
 Usuario=usuarioId;ChamadasAtivacao++;OperacaoAtivacao=0;
 return Task.FromResult<VidaCapacidadeResponse?>(CapacidadeDisponivel?new(2,0,2,1,1,true,false,true):new(null,null,null,1,null,false,false,false));}
 public Task<ResultadoAtivacaoVida> InativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>Ativacao(usuarioId,id,dados,1);
 public Task<ResultadoAtivacaoVida> ReativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>Ativacao(usuarioId,id,dados,2);
 private Task<ResultadoAtivacaoVida> Ativacao(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,int op){
 Usuario=usuarioId;ChamadasAtivacao++;OperacaoAtivacao=op;IdAtivacao=id;VersaoAtivacao=dados.VersaoRegistro;
 return Task.FromResult(new ResultadoAtivacaoVida(StatusAtivacao,StatusAtivacao==StatusAtivacaoVida.Sucesso && !AtivacaoSemVida?new VidaResponse(id,"Teste",null,null,null,null,null,(byte)(op==1?2:1),1,true,DateTime.UtcNow,DateTime.UtcNow,new byte[]{8,7,6,5,4,3,2,1}):null));}
 public StatusExclusaoVida StatusExclusao;
 public StatusRecuperacaoVida StatusRecuperacao;
 public bool LixeiraAusente;
 public int ChamadasLixeira;
 private VidaLixeiraResponse Item()=>new(Id,"Teste",null,null,DateTime.UtcNow,DateTime.UtcNow.AddDays(30),false,new byte[8]);
 public Task<ResultadoExclusaoVida> SolicitarExclusaoAsync(Guid usuarioId,Guid id,VidaExclusaoRequest dados,CancellationToken ct=default) {Usuario=usuarioId;ChamadasLixeira++;return Task.FromResult(new ResultadoExclusaoVida(StatusExclusao,StatusExclusao==StatusExclusaoVida.Sucesso?Item():null));}
 public Task<VidaLixeiraListaResponse?> ListarLixeiraAsync(Guid usuarioId,CancellationToken ct=default) {Usuario=usuarioId;ChamadasLixeira++;return Task.FromResult<VidaLixeiraListaResponse?>(LixeiraAusente?null:new(new[]{Item()}));}
 public Task<VidaLixeiraResponse?> ObterLixeiraAsync(Guid usuarioId,Guid id,CancellationToken ct=default) {Usuario=usuarioId;ChamadasLixeira++;return Task.FromResult<VidaLixeiraResponse?>(LixeiraAusente?null:Item());}
 public Task<ResultadoRecuperacaoVida> RecuperarAsync(Guid usuarioId,Guid id,VidaRecuperacaoRequest dados,CancellationToken ct=default) {Usuario=usuarioId;ChamadasLixeira++;return Task.FromResult(new ResultadoRecuperacaoVida(StatusRecuperacao,StatusRecuperacao==StatusRecuperacaoVida.Sucesso?new VidaResponse(id,"Teste",null,null,null,null,null,1,1,true,DateTime.UtcNow,null,new byte[8]):null));}
 public VidaEdicaoRequest? Edicao;
 public Guid IdEditado;
 public StatusEdicaoVida StatusEdicao;
 public Task<ResultadoEdicaoVida> EditarAsync(Guid usuarioId,Guid id,VidaEdicaoRequest dados,CancellationToken ct=default) {
 Usuario=usuarioId; IdEditado=id; Edicao=dados;
 return Task.FromResult(new ResultadoEdicaoVida(StatusEdicao,StatusEdicao==StatusEdicaoVida.Sucesso?new VidaResponse(id,dados.Nome,dados.Descricao,null,null,dados.Icone,dados.Cor,1,1,true,DateTime.UtcNow,DateTime.UtcNow,new byte[]{1,2,3,4,5,6,7,8}):null));
 }
 public Guid Id=Guid.NewGuid(), Usuario;
 public VidaRequest? Dados;
 public VidaFiltro? Filtro;
 public StatusCriacaoVida Status;
 public bool IdCriacaoNulo;
 public bool AtivacaoSemVida;
 public Task<ResultadoCriacaoVida> CriarAsync(Guid u,VidaRequest dados,CancellationToken ct=default) {Usuario=u;Dados=dados;return Task.FromResult(new ResultadoCriacaoVida(Status,IdCriacaoNulo?(Guid?)null:Id));}
 public Task<VidaResponse?> ObterAsync(Guid u,Guid id,CancellationToken ct=default) {Usuario=u;return Task.FromResult<VidaResponse?>(id==Id?new(Id,"Teste",null,null,null,null,null,1,1,true,DateTime.UtcNow,null,new byte[8]):null);}
 public Task<VidaListaResponse?> ListarAsync(Guid u,VidaFiltro filtro,CancellationToken ct=default) {Usuario=u;Filtro=filtro;return Task.FromResult<VidaListaResponse?>(new(CapacidadeListagem ?? new(2,0,2,0,2,true,true,true),Array.Empty<VidaResponse>()));}
}
 [Theory]
 [InlineData(0,false)][InlineData(0,true)][InlineData(1,false)][InlineData(1,true)][InlineData(2,false)][InlineData(2,true)]
 public async Task Vidas_Acesso(int op,bool troca) {
 var u=CriarUsuario(true,troca);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);if(troca)client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId,true));
 using var r=op switch {0=>await client.GetAsync("/api/vidas"),1=>await client.GetAsync("/api/vidas/"+repo.Id),_=>await client.PostAsJsonAsync("/api/vidas",new{nome="Teste"})};Assert.Equal(troca?403:401,(int)r.StatusCode);Assert.Equal(Guid.Empty,repo.Usuario);
 }
 [Theory]
 [InlineData(StatusCriacaoVida.Sucesso,201,null)]
 [InlineData(StatusCriacaoVida.LimiteAtingido,409,"VIDA_LIMITE_ATINGIDO")]
 [InlineData(StatusCriacaoVida.CategoriaIndisponivel,409,"VIDA_CATEGORIA_INDISPONIVEL")]
 [InlineData(StatusCriacaoVida.CapacidadeIndisponivel,503,"VIDA_CAPACIDADE_INDISPONIVEL")]
 [InlineData(StatusCriacaoVida.NaoEncontrado,404,null)]
 public async Task Vidas_Post(StatusCriacaoVida status,int esperado,string? codigo) {
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake{Status=status};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await client.PostAsJsonAsync("/api/vidas",new{nome=" Teste ",usuarioId=Guid.NewGuid()});Assert.Equal(esperado,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);Assert.Equal("Teste",repo.Dados!.Nome);
 if(codigo!=null){using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());Assert.Equal(codigo,j.RootElement.GetProperty("codigo").GetString());}
 if(esperado==201){Assert.EndsWith("/"+repo.Id,r.Headers.Location!.ToString());using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());Assert.Equal(repo.Id,j.RootElement.GetProperty("vidaId").GetGuid());}
 }
 [Fact] public async Task Vidas_Consultas() {
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 Assert.Equal(400,(int)(await client.PostAsJsonAsync("/api/vidas",new{nome=" "})).StatusCode);Assert.Equal(Guid.Empty,repo.Usuario);
 using var r=await client.GetAsync("/api/vidas?somenteProprias=true");Assert.Equal(200,(int)r.StatusCode);Assert.True(r.Headers.CacheControl?.NoStore==true);Assert.True(repo.Filtro!.SomenteProprias);Assert.Equal(200,(int)(await client.GetAsync("/api/vidas/"+repo.Id)).StatusCode);Assert.Equal(404,(int)(await client.GetAsync("/api/vidas/"+Guid.NewGuid())).StatusCode);Assert.Equal(400,(int)(await client.GetAsync("/api/vidas?somenteProprias=true&somenteCompartilhadas=true")).StatusCode);
 }


 [Theory][InlineData(false)][InlineData(true)]
 public async Task Vidas_Put_Acesso(bool troca) {
 var u=CriarUsuario(true,troca);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);if(troca)client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId,true));
 using var r=await client.PutAsJsonAsync("/api/vidas/"+repo.Id,new VidaEdicaoRequest{Nome="Teste",VersaoRegistro=new byte[8]});Assert.Equal(troca?403:401,(int)r.StatusCode);Assert.Null(repo.Edicao);
 }
 [Theory]
 [InlineData(StatusEdicaoVida.Sucesso,200,null)]
 [InlineData(StatusEdicaoVida.NaoEncontrado,404,null)]
 [InlineData(StatusEdicaoVida.NaoPermitida,403,"VIDA_EDICAO_NAO_PERMITIDA")]
 [InlineData(StatusEdicaoVida.Inativa,409,"VIDA_INATIVA")]
 [InlineData(StatusEdicaoVida.CategoriaIndisponivel,409,"VIDA_CATEGORIA_INDISPONIVEL")]
 [InlineData(StatusEdicaoVida.VersaoDesatualizada,409,"VIDA_VERSAO_DESATUALIZADA")]
 public async Task Vidas_Put_Status(StatusEdicaoVida status,int esperado,string? codigo) {
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake{StatusEdicao=status};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await client.PutAsJsonAsync("/api/vidas/"+repo.Id,new {nome=" Novo ",descricao=(string?)null,categoriaVidaId=(Guid?)null,icone=(string?)null,cor=(string?)null,versaoRegistro=new byte[8],usuarioId=Guid.NewGuid()});Assert.Equal(esperado,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);Assert.Equal(repo.Id,repo.IdEditado);Assert.Equal("Novo",repo.Edicao!.Nome);
 if(codigo!=null){using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());Assert.Equal(codigo,j.RootElement.GetProperty("codigo").GetString());}
 if(esperado==200){var v=await r.Content.ReadFromJsonAsync<VidaResponse>();Assert.NotNull(v);Assert.Equal(repo.Id,v.VidaId);Assert.Equal("Novo",v.Nome);Assert.Equal(new byte[]{1,2,3,4,5,6,7,8},v.VersaoRegistro);Assert.True(r.Headers.CacheControl?.NoStore==true);}
 }
 [Theory]
 [InlineData("nome")][InlineData("descricao")][InlineData("categoriaVidaId")][InlineData("icone")][InlineData("cor")][InlineData("versaoRegistro")][InlineData("base64")]
 public async Task Vidas_Put_JsonInvalido(string campo) {
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 var corpo=new Dictionary<string,object?>{{"nome","Teste"},{"descricao",null},{"categoriaVidaId",null},{"icone",null},{"cor",null},{"versaoRegistro",new byte[8]}};
 if(campo=="base64")corpo["versaoRegistro"]="!!!";else corpo.Remove(campo);
 using var r=await client.PutAsJsonAsync("/api/vidas/"+repo.Id,corpo);Assert.Equal(400,(int)r.StatusCode);Assert.Null(repo.Edicao);
 }


 private static Task<HttpResponseMessage> OperacaoLixeira(HttpClient client,Guid id,int op)=>op switch {
 0=>client.PostAsJsonAsync($"/api/vidas/{id}/solicitar-exclusao",new VidaExclusaoRequest{NomeConfirmacao="Teste",VersaoRegistro=new byte[8]}),
 1=>client.GetAsync("/api/vidas/lixeira"),2=>client.GetAsync($"/api/vidas/lixeira/{id}"),
 _=>client.PostAsJsonAsync($"/api/vidas/{id}/recuperar",new VidaRecuperacaoRequest{VersaoRegistro=new byte[8]})};
 [Theory]
 [InlineData(0,false)]
 [InlineData(0,true)]
 [InlineData(1,false)]
 [InlineData(1,true)]
 [InlineData(2,false)]
 [InlineData(2,true)]
 [InlineData(3,false)]
 [InlineData(3,true)]
 public async Task LixeiraAcesso(int op,bool troca){
 var u=CriarUsuario(true,troca);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);if(troca)client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId,true));
 using var r=await OperacaoLixeira(client,repo.Id,op);Assert.Equal(troca?403:401,(int)r.StatusCode);Assert.Equal(0,repo.ChamadasLixeira);
 }
 [Theory]
 [InlineData(0,(int)StatusExclusaoVida.Sucesso,200,null)]
 [InlineData(0,(int)StatusExclusaoVida.NaoEncontrado,404,null)]
 [InlineData(0,(int)StatusExclusaoVida.NaoPermitida,403,"VIDA_EXCLUSAO_NAO_PERMITIDA")]
 [InlineData(0,(int)StatusExclusaoVida.NomeInvalido,409,"VIDA_NOME_CONFIRMACAO_INVALIDO")]
 [InlineData(0,(int)StatusExclusaoVida.VersaoDesatualizada,409,"VIDA_VERSAO_DESATUALIZADA")]
 [InlineData(0,(int)StatusExclusaoVida.JaSolicitada,409,"VIDA_EXCLUSAO_JA_SOLICITADA")]
 [InlineData(3,(int)StatusRecuperacaoVida.Sucesso,200,null)]
 [InlineData(3,(int)StatusRecuperacaoVida.NaoEncontrado,404,null)]
 [InlineData(3,(int)StatusRecuperacaoVida.NaoPermitida,409,"VIDA_RECUPERACAO_NAO_PERMITIDA")]
 [InlineData(3,(int)StatusRecuperacaoVida.PrazoExpirado,409,"VIDA_PRAZO_RECUPERACAO_EXPIRADO")]
 [InlineData(3,(int)StatusRecuperacaoVida.VersaoDesatualizada,409,"VIDA_VERSAO_DESATUALIZADA")]
 [InlineData(3,(int)StatusRecuperacaoVida.LimiteAtingido,409,"VIDA_LIMITE_ATINGIDO")]
 [InlineData(3,(int)StatusRecuperacaoVida.CapacidadeIndisponivel,503,"VIDA_CAPACIDADE_INDISPONIVEL")]
 public async Task LixeiraStatus(int op,int status,int esperado,string? codigo){
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake{StatusExclusao=(StatusExclusaoVida)status,StatusRecuperacao=(StatusRecuperacaoVida)status};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await OperacaoLixeira(client,repo.Id,op);Assert.Equal(esperado,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);Assert.Equal(1,repo.ChamadasLixeira);
 if(codigo!=null){using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());Assert.Equal(codigo,j.RootElement.GetProperty("codigo").GetString());}
 if(esperado==200){using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());Assert.Equal(repo.Id,j.RootElement.GetProperty("vidaId").GetGuid());Assert.True(r.Headers.CacheControl?.NoStore==true);}
 }
 [Theory][InlineData(1,false)][InlineData(2,false)][InlineData(1,true)][InlineData(2,true)]
 public async Task LixeiraConsultas(int op,bool ausente){
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake{LixeiraAusente=ausente};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await OperacaoLixeira(client,repo.Id,op);Assert.Equal(ausente?404:200,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);
 if(!ausente){using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());var item=op==1?j.RootElement.GetProperty("vidas")[0]:j.RootElement;Assert.Equal(repo.Id,item.GetProperty("vidaId").GetGuid());Assert.False(item.TryGetProperty("descricao",out _));Assert.True(r.Headers.CacheControl?.NoStore==true);}
 }
 [Theory][InlineData(0,"nomeConfirmacao")][InlineData(0,"versaoRegistro")][InlineData(0,"base64")][InlineData(3,"versaoRegistro")][InlineData(3,"base64")]
 public async Task LixeiraJsonInvalido(int op,string campo){
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 var corpo=new Dictionary<string,object?>{{"versaoRegistro",new byte[8]}};if(op==0)corpo["nomeConfirmacao"]="Teste";if(campo=="base64")corpo["versaoRegistro"]="!!!";else corpo.Remove(campo);
 using var r=await client.PostAsJsonAsync($"/api/vidas/{repo.Id}/"+(op==0?"solicitar-exclusao":"recuperar"),corpo);Assert.Equal(400,(int)r.StatusCode);Assert.Equal(0,repo.ChamadasLixeira);
 }

 private static Task<HttpResponseMessage> OperacaoCapacidadeHttp(HttpClient client,Guid id,int op)=>op==0?client.GetAsync("/api/vidas/capacidade"):client.PostAsJsonAsync($"/api/vidas/{id}/"+(op==1?"inativar":"reativar"),new VidaAtivacaoRequest{VersaoRegistro=new byte[]{1,2,3,4,5,6,7,8}});
 [Theory]
 [InlineData(0,false)][InlineData(1,false)][InlineData(2,false)]
 [InlineData(0,true)][InlineData(1,true)][InlineData(2,true)]
 public async Task CapacidadeAtivacaoHttpAcesso(int op,bool troca){
 var u=CriarUsuario(true,troca);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake();
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);if(troca)client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId,true));
 using var r=await OperacaoCapacidadeHttp(client,repo.Id,op);Assert.Equal(troca?403:401,(int)r.StatusCode);Assert.Equal(0,repo.ChamadasAtivacao);
 }
 [Theory]
 [InlineData(null,false)]
 [InlineData(0,true)]
 [InlineData(1,true)]
 [InlineData(1,false)]
 public async Task CapacidadeContratoHttpListagem(int? usadas,bool disponivel){
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);
 var repo=new VidaFake{CapacidadeListagem=disponivel?new(2,0,2,usadas,2-usadas,true,false,true):new(null,null,null,usadas,null,false,false,false)};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await client.GetAsync("/api/vidas");Assert.Equal(200,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);
 using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());var cap=j.RootElement.GetProperty("capacidade");var campo=cap.GetProperty("vidasUtilizadas");
 Assert.Equal(disponivel,cap.GetProperty("disponivel").GetBoolean());Assert.Equal(disponivel,cap.GetProperty("podeCriarVida").GetBoolean());
 if(usadas.HasValue)Assert.Equal(usadas.Value,campo.GetInt32());else Assert.Equal(System.Text.Json.JsonValueKind.Null,campo.ValueKind);
 if(!disponivel)Assert.Equal(System.Text.Json.JsonValueKind.Null,cap.GetProperty("limiteTotal").ValueKind);
 Assert.Equal(System.Text.Json.JsonValueKind.Array,j.RootElement.GetProperty("vidas").ValueKind);
 }
 [Theory]
 [InlineData(true)][InlineData(false)]
 public async Task CapacidadeAtivacaoHttpConsulta(bool disponivel){
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake{CapacidadeDisponivel=disponivel};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await OperacaoCapacidadeHttp(client,repo.Id,0);Assert.Equal(disponivel?200:503,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);Assert.Equal(1,repo.ChamadasAtivacao);Assert.Equal(0,repo.OperacaoAtivacao);
 using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());var item=j.RootElement;
 if(disponivel){Assert.True(item.GetProperty("disponivel").GetBoolean());Assert.False(item.GetProperty("provisoria").GetBoolean());Assert.Equal(2,item.GetProperty("limiteTotal").GetInt32());Assert.Equal(1,item.GetProperty("vidasUtilizadas").GetInt32());Assert.Equal(1,item.GetProperty("vidasDisponiveis").GetInt32());Assert.True(item.GetProperty("podeCriarVida").GetBoolean());Assert.True(r.Headers.CacheControl?.NoStore==true);}
 else Assert.Equal("VIDA_CAPACIDADE_INDISPONIVEL",item.GetProperty("codigo").GetString());
 }
 [Theory]
 [InlineData(1,StatusAtivacaoVida.Sucesso,200,null)]
 [InlineData(2,StatusAtivacaoVida.Sucesso,200,null)]
 [InlineData(2,StatusAtivacaoVida.LimiteAtingido,409,"VIDA_LIMITE_ATINGIDO")]
 [InlineData(2,StatusAtivacaoVida.CapacidadeIndisponivel,503,"VIDA_CAPACIDADE_INDISPONIVEL")]
 public async Task CapacidadeAtivacaoHttpStatus(int op,StatusAtivacaoVida status,int esperado,string? codigo){
 var u=CriarUsuario(true);var sessao=CriarSessao(u.UsuarioId);var repo=new VidaFake{StatusAtivacao=status};
 await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
 using var client=CriarClient(factory);client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
 using var r=await OperacaoCapacidadeHttp(client,repo.Id,op);Assert.Equal(esperado,(int)r.StatusCode);Assert.Equal(u.UsuarioId,repo.Usuario);Assert.Equal(1,repo.ChamadasAtivacao);Assert.Equal(op,repo.OperacaoAtivacao);Assert.Equal(repo.Id,repo.IdAtivacao);Assert.Equal(new byte[]{1,2,3,4,5,6,7,8},repo.VersaoAtivacao);
 using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());var item=j.RootElement;
 if(esperado==200){Assert.Equal(repo.Id,item.GetProperty("vidaId").GetGuid());Assert.Equal(op==1?2:1,item.GetProperty("statusVida").GetInt32());Assert.Equal(new byte[]{8,7,6,5,4,3,2,1},item.GetProperty("versaoRegistro").GetBytesFromBase64());Assert.True(r.Headers.CacheControl?.NoStore==true);}
 else Assert.Equal(codigo,item.GetProperty("codigo").GetString());
 }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public async Task RevisaoContratoHttpCriacaoInconsistente(bool categoria,bool nulo)
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId);
        var cat=new CategoriaFake { Status=StatusOperacaoCategoria.Sucesso, Id=Guid.Empty, IdCriacaoNulo=nulo };
        var vida=new VidaFake { Status=StatusCriacaoVida.Sucesso, Id=Guid.Empty, IdCriacaoNulo=nulo };
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:cat,vidaRepository:vida);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.PostAsJsonAsync(categoria?RotaCategorias:"/api/vidas",new {nome="Teste"});
        Assert.Equal(u.UsuarioId,categoria?cat.Usuario:vida.Usuario);
        Assert.Null(r.Headers.Location);
        await ConferirErroRevisaoContrato(r,500,"Erro interno","Ocorreu um erro inesperado. Tente novamente.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RevisaoContratoHttpAtivacaoSemVida(int op)
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId);
        var repo=new VidaFake { StatusAtivacao=StatusAtivacaoVida.Sucesso, AtivacaoSemVida=true };
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),vidaRepository:repo);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await OperacaoCapacidadeHttp(client,repo.Id,op);
        Assert.Equal(1,repo.ChamadasAtivacao); Assert.Equal(op,repo.OperacaoAtivacao);
        await ConferirErroRevisaoContrato(r,500,"Erro interno","Ocorreu um erro inesperado. Tente novamente.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevisaoContratoHttpCategoriaIdentificador(bool vazio)
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new CategoriaFake();
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:repo);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.GetAsync(RotaCategorias+"/"+(vazio?Guid.Empty.ToString():"invalido"));
        Assert.Equal(Guid.Empty,repo.Usuario);
        if(vazio) await ConferirErroRevisaoContrato(r,400,"Dados inválidos","Identificador inválido.");
        else Assert.Equal(404,(int)r.StatusCode);
    }

    [Fact]
    public async Task RevisaoContratoHttpParametroIndisponivel()
    {
        var u=CriarUsuario(true); var sessao=CriarSessao(u.UsuarioId); var repo=new CategoriaFake { Indisponivel=true };
        await using var factory=new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),new AutenticacaoRepositoryHttpFake(sessao),new UsuarioRepositoryHttpFake(u),categoriaRepository:repo);
        using var client=CriarClient(factory); client.DefaultRequestHeaders.Authorization=new("Bearer",CriarToken(u.UsuarioId,sessao.SessaoId));
        using var r=await client.PostAsJsonAsync(RotaCategorias,new {nome="Teste"});
        Assert.Equal(u.UsuarioId,repo.Usuario);
        await ConferirErroRevisaoContrato(r,503,"Serviço indisponível","Não foi possível concluir a operação neste momento.");
    }

    [Theory]
    [InlineData(1, StatusAtivacaoVida.NaoPermitida, 403, "VIDA_INATIVACAO_NAO_PERMITIDA")]
    [InlineData(1, StatusAtivacaoVida.NaoEncontrado, 404, null)]
    [InlineData(1, StatusAtivacaoVida.EstadoInvalido, 409, "VIDA_INATIVACAO_NAO_PERMITIDA")]
    [InlineData(1, StatusAtivacaoVida.VersaoDesatualizada, 409, "VIDA_VERSAO_DESATUALIZADA")]
    [InlineData(2, StatusAtivacaoVida.NaoPermitida, 403, "VIDA_REATIVACAO_NAO_PERMITIDA")]
    [InlineData(2, StatusAtivacaoVida.NaoEncontrado, 404, null)]
    [InlineData(2, StatusAtivacaoVida.EstadoInvalido, 409, "VIDA_REATIVACAO_NAO_PERMITIDA")]
    [InlineData(2, StatusAtivacaoVida.VersaoDesatualizada, 409, "VIDA_VERSAO_DESATUALIZADA")]
    public async Task RevisaoCoberturaHttpAtivacaoStatus(int op, StatusAtivacaoVida status, int esperado, string? codigo)
    {
        var u = CriarUsuario(true);
        var sessao = CriarSessao(u.UsuarioId);
        var repo = new VidaFake { StatusAtivacao = status };
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),
            new AutenticacaoRepositoryHttpFake(sessao), new UsuarioRepositoryHttpFake(u), vidaRepository: repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId));
        using var r = await OperacaoCapacidadeHttp(client, repo.Id, op);
        Assert.Equal(esperado, (int)r.StatusCode);
        Assert.Equal(1, repo.ChamadasAtivacao);
        Assert.Equal(u.UsuarioId, repo.Usuario);
        Assert.Equal(op, repo.OperacaoAtivacao);
        Assert.Equal(repo.Id, repo.IdAtivacao);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, repo.VersaoAtivacao);
        Assert.True(r.Headers.CacheControl?.NoStore == true);
        if (codigo is not null)
        {
            using var j = System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            Assert.Equal(codigo, j.RootElement.GetProperty("codigo").GetString());
        }
    }

    [Theory]
    [InlineData(1, "{}")]
    [InlineData(1, "{\"versaoRegistro\":null}")]
    [InlineData(1, "{\"versaoRegistro\":\"!!!\"}")]
    [InlineData(1, "{\"versaoRegistro\":\"\"}")]
    [InlineData(1, "{\"versaoRegistro\": \"AAAAAAAAAA==\"}")]
    [InlineData(1, "{\"versaoRegistro\": \"AAAAAAAAAAAA\"}")]
    [InlineData(1, "{\"versaoRegistro\":")]
    [InlineData(2, "{}")]
    [InlineData(2, "{\"versaoRegistro\":null}")]
    [InlineData(2, "{\"versaoRegistro\":\"!!!\"}")]
    [InlineData(2, "{\"versaoRegistro\":\"\"}")]
    [InlineData(2, "{\"versaoRegistro\": \"AAAAAAAAAA==\"}")]
    [InlineData(2, "{\"versaoRegistro\": \"AAAAAAAAAAAA\"}")]
    [InlineData(2, "{\"versaoRegistro\":")]
    public async Task RevisaoCoberturaHttpAtivacaoJson(int op, string json)
    {
        var u = CriarUsuario(true);
        var sessao = CriarSessao(u.UsuarioId);
        var repo = new VidaFake();
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),
            new AutenticacaoRepositoryHttpFake(sessao), new UsuarioRepositoryHttpFake(u), vidaRepository: repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId));
        using var corpo = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var r = await client.PostAsync($"/api/vidas/{repo.Id}/" + (op == 1 ? "inativar" : "reativar"), corpo);
        Assert.Equal(400, (int)r.StatusCode);
        Assert.Equal(0, repo.ChamadasAtivacao);
        Assert.Equal(-1, repo.OperacaoAtivacao);
        Assert.Equal(Guid.Empty, repo.Usuario);
        Assert.Null(repo.VersaoAtivacao);
        Assert.True(r.Headers.CacheControl?.NoStore == true);
    }

    [Theory]
    [InlineData(1, true, 400)]
    [InlineData(1, false, 404)]
    [InlineData(2, true, 400)]
    [InlineData(2, false, 404)]
    public async Task RevisaoCoberturaHttpAtivacaoIdentificador(int op, bool vazio, int esperado)
    {
        var u = CriarUsuario(true);
        var sessao = CriarSessao(u.UsuarioId);
        var repo = new VidaFake();
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(),
            new AutenticacaoRepositoryHttpFake(sessao), new UsuarioRepositoryHttpFake(u), vidaRepository: repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId));
        var id = vazio ? Guid.Empty.ToString() : "invalido";
        using var r = await client.PostAsJsonAsync($"/api/vidas/{id}/" + (op == 1 ? "inativar" : "reativar"),
            new VidaAtivacaoRequest { VersaoRegistro = new byte[8] });
        Assert.Equal(esperado, (int)r.StatusCode);
        Assert.Equal(0, repo.ChamadasAtivacao);
        Assert.Equal(-1, repo.OperacaoAtivacao);
        Assert.Equal(Guid.Empty, repo.Usuario);
        Assert.Null(repo.VersaoAtivacao);
        Assert.True(r.Headers.CacheControl?.NoStore == true);
        if (vazio)
            await ConferirErroRevisaoContrato(r, 400, "Dados inválidos", "Identificador inválido.");
    }

    private static async Task ConferirErroRevisaoContrato(HttpResponseMessage r,int status,string titulo,string detalhe)
    {
        Assert.Equal(status,(int)r.StatusCode);
        Assert.True(r.Headers.CacheControl?.NoStore==true);
        Assert.Contains(r.Headers.Pragma,p=>p.Name=="no-cache");
        Assert.Equal("application/problem+json",r.Content.Headers.ContentType?.MediaType);
        using var j=System.Text.Json.JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal(status,j.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(titulo,j.RootElement.GetProperty("title").GetString());
        Assert.Equal(detalhe,j.RootElement.GetProperty("detail").GetString());
    }

    private sealed class OnboardingFake : IOnboardingUsuarioRepository
    {
        public Guid Id {get;private set;}
        public ResultadoAcaoOnboarding Resultado {get;init;}
        public Task<OnboardingUsuarioResponse?> ObterAsync(Guid id,CancellationToken ct=default) { Id=id; return Task.FromResult<OnboardingUsuarioResponse?>(new(true,0,0,0,0,0,100,Array.Empty<EtapaOnboardingResponse>())); }
        public Task<ResultadoAcaoOnboarding> AplicarAsync(Guid id,int etapaId,AcaoOnboardingRequest request,CancellationToken ct=default) { Id=id; return Task.FromResult(Resultado); }
    }

    private sealed class PreferenciasFake : IPreferenciasUsuarioRepository
    {
        public Guid Id {get;private set;}
        public PreferenciasUsuarioResponse? Dados {get;private set;}
        public Task<PreferenciasUsuarioResponse?> ObterAsync(Guid id,CancellationToken ct=default) { Id=id; return Task.FromResult<PreferenciasUsuarioResponse?>(PreferenciasUsuarioResponse.Padrao); }
        public Task<bool> AtualizarAsync(Guid id,PreferenciasUsuarioResponse dados,CancellationToken ct=default) { Id=id; Dados=dados; return Task.FromResult(true); }
    }

    private static ApiParallelMeFactory CriarFactoryAutorizacao(
        Usuario usuario,
        Sessao? sessao,
        bool simularIndisponibilidade = false,
        bool simularIndisponibilidadeUsuario = false,
        bool simularCancelamento = false,
        TaskCompletionSource? consultaSessaoIniciada = null)
    {
        return new ApiParallelMeFactory(
            new AutenticacaoServiceHttpFake(),
            new AutenticacaoRepositoryHttpFake(
                sessao,
                simularIndisponibilidade,
                simularCancelamento,
                consultaSessaoIniciada),
            new UsuarioRepositoryHttpFake(
                usuario,
                simularIndisponibilidadeUsuario));
    }


    private static Usuario CriarUsuario(bool confirmarEmail, bool exigeTrocaSenha = false)
    {
        var agora = DateTime.UtcNow;

        var usuario = Usuario.Criar(
            nome: "UsuÃ¡rio",
            sobrenome: "Teste",
            email: "teste@example.com",
            emailNormalizado: "TESTE@EXAMPLE.COM",
            dataNascimento: new DateOnly(1990, 1, 1),
            versaoTermos: "1.0",
            dataAceiteTermos: agora,
            versaoPrivacidade: "1.0",
            dataAceitePrivacidade: agora,
            passwordHash: "hash-teste",
            algoritmoHash: "PBKDF2-HMAC-SHA256",
            parametrosHash: "{}");

        if (confirmarEmail)
            usuario.ConfirmarEmail();

        typeof(Credencial).GetProperty(nameof(Credencial.ExigirTrocaSenha))!
            .SetValue(usuario.Credencial, exigeTrocaSenha);

        return usuario;
    }

    private static Sessao CriarSessao(Guid usuarioId)
    {
        return Sessao.Criar(
            usuarioId,
            dispositivoId: null,
            enderecoIP: "127.0.0.1",
            userAgent: "ParallelMe-IntegrationTests",
            dataExpiracao: DateTime.UtcNow.AddDays(1));
    }

    
    
    private static Sessao CriarSessaoExpirada(Guid usuarioId)
    {
        var sessao = CriarSessao(usuarioId);

        typeof(Sessao)
            .GetProperty(nameof(Sessao.DataExpiracao))!
            .SetValue(sessao, DateTime.UtcNow.AddMinutes(-10));

        return sessao;
    }

    
    
    [Theory]
    [InlineData("sub")]
    [InlineData("sid")]
    public async Task RevisaoSegurancaHttpClaimsDuplicados(string claim)
    {
        var u = CriarUsuario(true, false); var sessao = CriarSessao(u.UsuarioId);
        var repo = new CategoriaFake();
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(), new AutenticacaoRepositoryHttpFake(sessao), new UsuarioRepositoryHttpFake(u), categoriaRepository: repo);
        using var client = CriarClient(factory);
        client.DefaultRequestHeaders.Authorization = new("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId, claimDuplicado: claim));
        using var r = await client.GetAsync(RotaCategorias);
        Assert.Equal(401, (int)r.StatusCode);
        Assert.Equal(Guid.Empty, repo.Usuario);
        VerificarHeadersDeSeguranca(r);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevisaoSegurancaHttpCacheAutorizacao(bool troca)
    {
        var u = CriarUsuario(true, troca); var sessao = CriarSessao(u.UsuarioId);
        var repo = new CategoriaFake();
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake(), new AutenticacaoRepositoryHttpFake(sessao), new UsuarioRepositoryHttpFake(u), categoriaRepository: repo);
        using var client = CriarClient(factory);
        if (troca) client.DefaultRequestHeaders.Authorization = new("Bearer", CriarToken(u.UsuarioId, sessao.SessaoId, true));
        using var r = await client.GetAsync(RotaCategorias);
        Assert.Equal(troca ? 403 : 401, (int)r.StatusCode);
        VerificarHeadersDeSeguranca(r);
    }

    [Fact]
    public async Task RevisaoSegurancaHttpCacheRateLimit()
    {
        await using var factory = new ApiParallelMeFactory(new AutenticacaoServiceHttpFake());
        using var client = CriarClient(factory);
        for (int i = 0; i < 11; i++)
        {
            using var r = await client.PostAsJsonAsync("/api/autenticacao/login", new AutenticarUsuarioRequest($"invalido{i}@example.com", "SenhaIncorreta123!"));
            Assert.Equal(i == 10 ? 429 : 401, (int)r.StatusCode);
            VerificarHeadersDeSeguranca(r);
        }
    }

    private static string CriarToken(
        Guid usuarioId,
        Guid sessaoId,
        bool exigeTrocaSenha = false,
        string? emissor = null,
        string? publico = null,
        DateTime? expiraEm = null,
        byte[]? chaveAssinatura = null,
        DateTime? validoAPartirDe = null,
        string[]? claimsTrocaSenha = null,
        string? claimDuplicado = null)
    {
        var credenciais = new SigningCredentials(
            new SymmetricSecurityKey(chaveAssinatura ?? SecretKey),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new Claim("sub", usuarioId.ToString()),
            new Claim("sid", sessaoId.ToString())
        };
        foreach (var valor in claimsTrocaSenha ?? new[] { exigeTrocaSenha ? "true" : "false" })
            claims.Add(new Claim("pwd_change_only", valor));

        if (claimDuplicado is not null)
            claims.Add(new Claim(claimDuplicado, claimDuplicado == "sub" ? usuarioId.ToString() : sessaoId.ToString()));

        var token = new JwtSecurityToken(
            issuer: emissor ?? Issuer,
            audience: publico ?? Audience,
            claims: claims,
            notBefore: validoAPartirDe ?? DateTime.UtcNow.AddMinutes(-1),
            expires: expiraEm ?? DateTime.UtcNow.AddMinutes(15),
            signingCredentials: credenciais);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }



    private static HttpClient CriarClient(ApiParallelMeFactory factory)
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "ParallelMe-IntegrationTests/1.0");

        return client;
    }

    private static void VerificarHeadersDeSeguranca(
        HttpResponseMessage resposta)
    {
        Assert.True(
            resposta.Headers.CacheControl?.NoStore == true);

        Assert.Contains(
            resposta.Headers.Pragma,
            valor => string.Equals(
                valor.Name,
                "no-cache",
                StringComparison.OrdinalIgnoreCase));
    }

    private sealed class ApiParallelMeFactory(
        AutenticacaoServiceHttpFake service,
        IAutenticacaoRepository? autenticacaoRepository = null,
        IUsuarioRepository? usuarioRepository = null,
        IPreferenciasUsuarioRepository? preferenciasRepository = null,
        IOnboardingUsuarioRepository? onboardingRepository = null,
        ICategoriaVidaRepository? categoriaRepository = null, IVidaRepository? vidaRepository = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((context, configuration) =>
            {
                // Remove a fonte dos User Secrets somente no ambiente de testes.
                for (var i = configuration.Sources.Count - 1; i >= 0; i--)
                {
                    if (configuration.Sources[i].GetType().Name ==
                        "UserSecretsConfigurationSource")
                    {
                        configuration.Sources.RemoveAt(i);
                    }
                }

                var configuracoes = new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ParallelMe"] =
                        "Server=localhost;Database=ParallelMe_Test;" +
                        "Trusted_Connection=True;TrustServerCertificate=True;",

                    ["Jwt:Issuer"] = Issuer,
                    ["Jwt:Audience"] = Audience,
                    ["Jwt:AccessTokenMinutes"] = "15",
                    ["Jwt:SecretKey"] = Convert.ToBase64String(SecretKey)
                };

                configuration.AddInMemoryCollection(configuracoes);
            });

            builder.ConfigureTestServices(services =>
            {
                services.AddControllers()
                    .AddApplicationPart(
                        typeof(AutorizacaoTesteController).Assembly);
                
                // Sobrescreve a chave JWT somente no ambiente de testes. Se retirar este bloco, na hora do test vai usar a chave de PROD e ai vai da erro pq vai estar usando chave de PROD no ambiente de TEST
                services.PostConfigure<JwtBearerOptions>(
                    JwtBearerDefaults.AuthenticationScheme,
                    options =>
                    {
                        options.TokenValidationParameters.IssuerSigningKey =
                            new SymmetricSecurityKey(SecretKey);
                    });
                //FIM ------------------------------------------------------------------

                services.RemoveAll<IAutenticacaoService>();
                services.AddSingleton<IAutenticacaoService>(service);

                if (autenticacaoRepository is not null)
                {
                    services.RemoveAll<IAutenticacaoRepository>();

                    services.AddSingleton<IAutenticacaoRepository>(
                        autenticacaoRepository);
                }

                if (vidaRepository is not null) { services.RemoveAll<IVidaRepository>(); services.AddSingleton<IVidaRepository>(vidaRepository); }
                if (categoriaRepository is not null)
                {
                    services.RemoveAll<ICategoriaVidaRepository>();
                    services.AddSingleton<ICategoriaVidaRepository>(categoriaRepository);
                }
                if (onboardingRepository is not null)
                {
                    services.RemoveAll<IOnboardingUsuarioRepository>();
                    services.AddSingleton<IOnboardingUsuarioRepository>(onboardingRepository);
                }

                if (preferenciasRepository is not null)
                {
                    services.RemoveAll<IPreferenciasUsuarioRepository>();
                    services.AddSingleton<IPreferenciasUsuarioRepository>(preferenciasRepository);
                }

                if (usuarioRepository is not null)
                {
                    services.RemoveAll<IUsuarioRepository>();

                    services.AddSingleton<IUsuarioRepository>(
                        usuarioRepository);
                }
            });
        }
    }

    
private sealed class AutenticacaoRepositoryHttpFake(
    Sessao? sessao,
    bool simularIndisponibilidade = false,
    bool simularCancelamento = false,
    TaskCompletionSource? consultaSessaoIniciada = null)
    : IAutenticacaoRepository
{
    public Task CriarSessaoAsync(
        Sessao novaSessao,
        TokenAtualizacao tokenAtualizacao,
        CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task<Sessao?> ObterSessaoPorIdAsync(
        Guid sessaoId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            sessao?.SessaoId == sessaoId ? sessao : null);
    }

    public async Task<Sessao?> ObterSessaoAtivaPorIdAsync(
        Guid sessaoId,
        CancellationToken cancellationToken = default)
    {
        if (simularIndisponibilidade)
        {
            throw new InvalidOperationException(
                "Falha simulada de conexÃ£o com o banco de dados.");
        }

        if (simularCancelamento)
        {
            consultaSessaoIniciada?.TrySetResult();

            await Task.Delay(
                Timeout.InfiniteTimeSpan,
                cancellationToken);
        }

        var sessaoAtiva =
            sessao?.SessaoId == sessaoId &&
            sessao.StatusSessao == Sessao.StatusAtiva &&
            sessao.DataExpiracao > DateTime.UtcNow
                ? sessao
                : null;

        return sessaoAtiva;
    }

    public Task EncerrarSessaoAsync(
        Guid sessaoId,
        string motivo,
        CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task EncerrarTodasSessoesAsync(
        Guid usuarioId,
        string motivo,
        CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task<RotacaoTokenResultado> RotacionarTokenAsync(
        byte[] hashTokenAtual,
        byte[] novoHashToken,
        DateTime novaDataExpiracao,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            new RotacaoTokenResultado(
                ResultadoRotacaoToken.TokenInvalido));
    }
}


    private sealed class UsuarioRepositoryHttpFake(
        Usuario? usuario,
        bool simularIndisponibilidade = false)
        : IUsuarioRepository
    {
        public AtualizarPerfilUsuarioRequest? PerfilAtualizado { get; private set; }
        public Guid? IdAtualizado { get; private set; }
        public Task<PerfilUsuarioResponse?> ObterPerfilAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult<PerfilUsuarioResponse?>(usuario is not null && usuario.UsuarioId == id ? new(id, usuario.Nome, usuario.Sobrenome, usuario.Email, usuario.DataNascimento, usuario.FotoPerfilUrl, usuario.EmailConfirmado, usuario.DataCriacao) : null);
        public Task<bool> AtualizarPerfilAsync(PerfilUsuarioResponse original, AtualizarPerfilUsuarioRequest request, CancellationToken ct = default)
        { IdAtualizado = original.UsuarioId; PerfilAtualizado = request; return Task.FromResult(true); }

        public Task<Usuario?> ObterPorIdAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (simularIndisponibilidade)
            {
                throw new InvalidOperationException(
                    "Falha simulada de conexÃ£o com o banco de dados.");
            }

            return Task.FromResult(
                usuario?.UsuarioId == usuarioId ? usuario : null);
        }

        public Task<Usuario?> ObterPorEmailNormalizadoAsync(
            string emailNormalizado,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                usuario?.EmailNormalizado == emailNormalizado
                    ? usuario
                    : null);
        }

        public Task<bool> EmailExisteAsync(
            string emailNormalizado,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AdicionarAsync(
            Usuario novoUsuario,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SalvarAlteracoesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<DateTime?> RegistrarFalhaLoginAsync(
            Guid usuarioId,
            short limiteTentativas,
            int duracaoBloqueioMinutos,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<DateTime?>(null);
        }

        public Task<bool> RegistrarLoginBemSucedidoAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(true);
        }
    }

        
    private sealed class AutenticacaoServiceHttpFake
        : IAutenticacaoService
    {
        public string? EnderecoIPRecebido { get; private set; }

        public string? UserAgentRecebido { get; private set; }

        public Guid? UsuarioIdSessaoEncerrada { get; private set; }

        public Guid? SessaoIdEncerrada { get; private set; }

        public Guid? UsuarioIdTodasSessoesEncerradas { get; private set; }

        public int QuantidadeLogouts { get; private set; }

        public int QuantidadeLogoutsTodos { get; private set; }

        public Task<AutenticarUsuarioResponse> AutenticarAsync(
            AutenticarUsuarioRequest request,
            string? enderecoIP,
            string? userAgent,
            CancellationToken cancellationToken = default)
        {
            EnderecoIPRecebido = enderecoIP;
            UserAgentRecebido = userAgent;

            if (request.Email == "valido@example.com")
            {
                return Task.FromResult(
                    new AutenticarUsuarioResponse(
                        Sucesso: true,
                        Codigo: "AUTENTICACAO_OK",
                        Mensagem: "AutenticaÃ§Ã£o realizada com sucesso.",
                        AccessToken: "access-token-teste",
                        RefreshToken: "refresh-token-teste",
                        AccessTokenExpiraEm: DateTime.UtcNow.AddMinutes(15),
                        ExigeTrocaSenha: false));
            }

            return Task.FromResult(
                new AutenticarUsuarioResponse(
                    Sucesso: false,
                    Codigo: "AUTENTICACAO_INVALIDA",
                    Mensagem: "E-mail ou senha invÃ¡lidos.",
                    AccessToken: null,
                    RefreshToken: null,
                    AccessTokenExpiraEm: null,
                    ExigeTrocaSenha: false));
        }

        public Task<RenovarTokenResponse> RenovarAsync(
            RenovarTokenRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request.RefreshToken == "refresh-valido")
            {
                return Task.FromResult(
                    new RenovarTokenResponse(
                        Sucesso: true,
                        Codigo: "TOKEN_RENOVADO",
                        Mensagem: "Token renovado com sucesso.",
                        AccessToken: "access-token-renovado-teste",
                        RefreshToken: "refresh-token-renovado-teste",
                        AccessTokenExpiraEm: DateTime.UtcNow.AddMinutes(15),
                        ExigeTrocaSenha: false));
            }

            return Task.FromResult(
                new RenovarTokenResponse(
                    Sucesso: false,
                    Codigo: "TOKEN_INVALIDO",
                    Mensagem: "NÃ£o foi possÃ­vel renovar a autenticaÃ§Ã£o.",
                    AccessToken: null,
                    RefreshToken: null,
                    AccessTokenExpiraEm: null,
                    ExigeTrocaSenha: false));
        }

        public Task EncerrarSessaoAsync(
            Guid usuarioId,
            Guid sessaoId,
            CancellationToken cancellationToken = default)
        {
            UsuarioIdSessaoEncerrada = usuarioId;
            SessaoIdEncerrada = sessaoId;
            QuantidadeLogouts++;

            return Task.CompletedTask;
        }

        public Task EncerrarTodasSessoesAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
        {
            UsuarioIdTodasSessoesEncerradas = usuarioId;
            QuantidadeLogoutsTodos++;

            return Task.CompletedTask;
        }
    }

}
