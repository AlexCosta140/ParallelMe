using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Application.Abstractions.Privacidade;

using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Privacidade;

[CollectionDefinition("Políticas vigentes SQL exclusivo", DisableParallelization = true)]
public sealed class PoliticasVigentesSqlCollection;

[Collection("Políticas vigentes SQL exclusivo")]
public sealed class GestaoPoliticasAceitesSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task PublicacaoPreservaVersoesEOAceiteConfirmaOTextoMostrado()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var titular = NovoUsuario();
        var uid = operador.UsuarioId;
        var dono = titular.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var codigo = $"TESTE_{Guid.NewGuid():N}".ToUpperInvariant();
        const string gestao = "/api/admin/privacidade/politicas";
        const string politicas = "/api/privacidade/politicas";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var equipe = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(operador, titular);
            await db.SaveChangesAsync();
            var sessaoEquipe = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoTitular = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoEquipe, sessaoTitular);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Políticas de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'PRIVACIDADE.GERIR_POLITICAS';
                """);

            await Conferir(cliente.GetAsync($"{politicas}/pendentes"), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessaoTitular);
            Autenticar(equipe, sessaoEquipe);
            await Conferir(cliente.GetAsync(gestao), HttpStatusCode.Forbidden);

            var texto = new TextoPolitica("Aviso de teste", "Texto inicial", null, false);
            var criacao = new CriarPolitica("OUTRA", codigo, "1.0", texto);
            var rascunho = await Salvar<PoliticaAdministrativa>(equipe.PostAsJsonAsync(gestao, criacao), HttpStatusCode.Created);
            var id = rascunho.PoliticaPrivacidadeId;
            var rota = $"{gestao}/{id}";
            Assert.False(rascunho.Ativa);
            Assert.Null(rascunho.DataPublicacao);
            await Conferir(equipe.PostAsJsonAsync(gestao, criacao), HttpStatusCode.Conflict);
            Assert.Equal(id, Assert.Single((await equipe.GetFromJsonAsync<ResumoPolitica[]>($"{gestao}?codigo={codigo}"))!).PoliticaPrivacidadeId);
            Assert.Equal(texto.Conteudo, (await equipe.GetFromJsonAsync<PoliticaAdministrativa>(rota))!.Conteudo);
            Assert.DoesNotContain((await cliente.GetFromJsonAsync<PoliticaParaAceite[]>($"{politicas}/pendentes"))!,
                p => p.PoliticaPrivacidadeId == id);

            var edicao = new EditarPolitica(texto with { Conteudo = "Texto atualizado\ncom acentuação" }, rascunho.VersaoGestao);
            var editada = await Salvar<PoliticaAdministrativa>(equipe.PutAsJsonAsync(rota, edicao), HttpStatusCode.OK);
            await Conferir(equipe.PutAsJsonAsync(rota, edicao), HttpStatusCode.Conflict);
            var publicada = await Salvar<PoliticaAdministrativa>(
                equipe.PutAsJsonAsync($"{rota}/publicacao", new AlterarPublicacao(editada.VersaoGestao)), HttpStatusCode.OK);
            Assert.True(publicada.Ativa);
            await Conferir(equipe.PutAsJsonAsync(rota, edicao with { VersaoGestao = publicada.VersaoGestao }), HttpStatusCode.Conflict);

            var pendente = Assert.Single((await cliente.GetFromJsonAsync<PoliticaParaAceite[]>($"{politicas}/pendentes"))!,
                p => p.PoliticaPrivacidadeId == id);
            Assert.Equal(edicao.Texto.Conteudo, pendente.Conteudo);
            await Conferir(cliente.PutAsJsonAsync($"{politicas}/{id}/aceite", new AceitarPolitica(new byte[32], null)),
                HttpStatusCode.Conflict);
            var aceitar = new AceitarPolitica(pendente.ConteudoHash, "1.0");
            await Conferir(cliente.PutAsJsonAsync($"{politicas}/{id}/aceite", aceitar), HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsJsonAsync($"{politicas}/{id}/aceite", aceitar), HttpStatusCode.NoContent);

            var nova = await Salvar<PoliticaAdministrativa>(equipe.PostAsJsonAsync(gestao, criacao with { Versao = "2.0" }),
                HttpStatusCode.Created);
            var novaRota = $"{gestao}/{nova.PoliticaPrivacidadeId}";
            var vigente = await Salvar<PoliticaAdministrativa>(
                equipe.PutAsJsonAsync($"{novaRota}/publicacao", new AlterarPublicacao(nova.VersaoGestao)), HttpStatusCode.OK);
            Assert.False((await equipe.GetFromJsonAsync<PoliticaAdministrativa>(rota))!.Ativa);
            Assert.Contains((await cliente.GetFromJsonAsync<PoliticaParaAceite[]>($"{politicas}/pendentes"))!,
                p => p.PoliticaPrivacidadeId == nova.PoliticaPrivacidadeId);
            var retirada = await Salvar<PoliticaAdministrativa>(
                equipe.PostAsJsonAsync($"{novaRota}/retirada", new AlterarPublicacao(vigente.VersaoGestao)), HttpStatusCode.OK);
            Assert.False(retirada.Ativa);
            await Conferir(cliente.PutAsJsonAsync($"{politicas}/{nova.PoliticaPrivacidadeId}/aceite",
                new AceitarPolitica(vigente.ConteudoHash!, null)), HttpStatusCode.NotFound);
            var aceito = Assert.Single((await cliente.GetFromJsonAsync<AceiteRegistrado[]>($"{politicas}/aceites"))!);
            Assert.Equal(id, aceito.PoliticaPrivacidadeId);
            Assert.Equal(pendente.ConteudoHash, aceito.TextoApresentadoHash);
            Assert.Empty((await equipe.GetFromJsonAsync<AceiteRegistrado[]>($"{politicas}/aceites"))!);
            Assert.Equal(new[] { "SUBSTITUIR_POLITICA", "PUBLICAR_POLITICA", "EDITAR_POLITICA", "CRIAR_POLITICA" },
                (await equipe.GetFromJsonAsync<EventoPolitica[]>($"{rota}/historico"))!.Select(e => e.Acao));

            var obrigatoria = await Salvar<PoliticaAdministrativa>(equipe.PostAsJsonAsync(gestao,
                criacao with { Versao = "3.0", Texto = texto with { Obrigatoria = true } }), HttpStatusCode.Created);
            var obrigatoriaRota = $"{gestao}/{obrigatoria.PoliticaPrivacidadeId}";
            var obrigatoriaVigente = await Salvar<PoliticaAdministrativa>(
                equipe.PutAsJsonAsync($"{obrigatoriaRota}/publicacao", new AlterarPublicacao(obrigatoria.VersaoGestao)),
                HttpStatusCode.OK);
            await Conferir(equipe.PostAsJsonAsync($"{obrigatoriaRota}/retirada", new AlterarPublicacao(obrigatoriaVigente.VersaoGestao)),
                HttpStatusCode.Conflict);
            var opcional = await Salvar<PoliticaAdministrativa>(
                equipe.PostAsJsonAsync(gestao, criacao with { Versao = "4.0" }), HttpStatusCode.Created);
            await Conferir(equipe.PutAsJsonAsync($"{gestao}/{opcional.PoliticaPrivacidadeId}/publicacao",
                new AlterarPublicacao(opcional.VersaoGestao)), HttpStatusCode.Conflict);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE privacidade.AceitesPoliticas WHERE UsuarioId = {dono};
                DELETE privacidade.PoliticasPrivacidade WHERE Codigo = {codigo};
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({uid}, {dono});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid}, {dono});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid}, {dono});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<T> Salvar<T>(Task<HttpResponseMessage> chamada, HttpStatusCode esperado) where T : class
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
        return Assert.IsType<T>(await resposta.Content.ReadFromJsonAsync<T>());
    }

    private static Usuario NovoUsuario()
    {
        var email = $"politicas-aceites-{Guid.NewGuid():N}@parallelme.local";
        var hash = new PasswordHasher().GerarHash("AcessoAdministrativoTeste123!");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Administração", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            hash.PasswordHash, hash.AlgoritmoHash, hash.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }

    private static void Autenticar(HttpClient cliente, Sessao sessao)
    {
        var jwt = new JwtSecurityToken(Issuer, Issuer, [
            new Claim("sub", sessao.UsuarioId.ToString()),
            new Claim("sid", sessao.SessaoId.ToString()),
            new Claim("pwd_change_only", "false")
        ],
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Chave), SecurityAlgorithms.HmacSha256));
        cliente.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
    }

    private sealed class FabricaApi(string conexao, DbContextOptions<ParallelMeDbContext> opcoes) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ParallelMe"] = conexao,
                ["OpenAI:ApiKey"] = "",
                ["ConfirmacaoEmail:Smtp:Host"] = "",
                ["Jwt:Issuer"] = Issuer,
                ["Jwt:Audience"] = Issuer,
                ["Jwt:SecretKey"] = Convert.ToBase64String(Chave)
            }));
            builder.ConfigureTestServices(services =>
            {
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
                {
                    jwt.TokenValidationParameters.ValidIssuer = Issuer;
                    jwt.TokenValidationParameters.ValidAudience = Issuer;
                    jwt.TokenValidationParameters.IssuerSigningKey = new SymmetricSecurityKey(Chave);
                });
                services.RemoveAll<ParallelMeDbContext>();
                services.AddScoped(_ => new ParallelMeDbContext(opcoes));
            });
        }
    }
}
