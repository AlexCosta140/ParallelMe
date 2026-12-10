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
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class CatalogoComercialAdministrativoSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task CatalogoExigePermissoesPreservaVersoesEAuditaAsAlteracoes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var anterior = await db.Database.SqlQueryRaw<PlanoAdministrativo>("""
            SELECT PlanoId, CodigoPlano, Nome, Descricao, ValorMensal, Moeda, QuantidadeVidasIncluidas, Ativo,
                DisponivelParaVenda, OrdemExibicao, VersaoCatalogo FROM assinaturas.Planos WHERE CodigoPlano = 'A'
            """).SingleAsync();
        var dataAnterior = await db.Database.SqlQuery<DateTime?>($"""
            SELECT DataAlteracao AS [Value] FROM assinaturas.Planos WHERE PlanoId = {anterior.PlanoId}
            """).SingleAsync();
        var usuario = NovoUsuario();
        var uid = usuario.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var codigo = $"TESTE_{Guid.NewGuid():N}".ToUpperInvariant();
        const string planos = "/api/admin/comercial/planos";
        const string creditos = "/api/admin/comercial/creditos/pacotes";
        const string espaco = "/api/admin/comercial/armazenamento/pacotes";
        var plano = $"{planos}/{anterior.PlanoId}";
        var planoEditado = new EditarPlanoComercial("Essencial de teste", "Preço promocional", 0m,
            anterior.OrdemExibicao, anterior.VersaoCatalogo);

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.Add(usuario);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();

            await Conferir(cliente.GetAsync(planos), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessao);
            await Conferir(cliente.GetAsync(planos), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {codigo}, N'Catálogo de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'COMERCIAL.CONSULTAR_CATALOGO';
                """);
            Assert.Contains((await cliente.GetFromJsonAsync<PlanoAdministrativo[]>(planos))!,
                p => p.PlanoId == anterior.PlanoId);
            Assert.Equal(anterior.ValorMensal, (await cliente.GetFromJsonAsync<PlanoAdministrativo>(plano))!.ValorMensal);
            await Conferir(cliente.PutAsJsonAsync(plano, planoEditado), HttpStatusCode.Forbidden);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'COMERCIAL.GERIR_CATALOGO';
                """);

            var editado = await Salvar<PlanoAdministrativo>(cliente.PutAsJsonAsync(plano, planoEditado), HttpStatusCode.OK);
            Assert.Equal(0m, editado.ValorMensal);
            await Conferir(cliente.PutAsJsonAsync(plano, planoEditado), HttpStatusCode.Conflict);
            await Conferir(cliente.PutAsJsonAsync(plano, planoEditado with
            {
                VersaoCatalogo = editado.VersaoCatalogo,
                ValorMensal = 1.234m
            }), HttpStatusCode.BadRequest);
            var publicado = await Salvar<PlanoAdministrativo>(
                cliente.PutAsJsonAsync($"{plano}/venda", new AlterarVendaPlano(true, editado.VersaoCatalogo)), HttpStatusCode.OK);
            Assert.True(publicado.DisponivelParaVenda);
            var retirado = await Salvar<PlanoAdministrativo>(
                cliente.PutAsJsonAsync($"{plano}/venda", new AlterarVendaPlano(false, publicado.VersaoCatalogo)), HttpStatusCode.OK);
            Assert.False(retirado.DisponivelParaVenda);
            await Conferir(cliente.PutAsJsonAsync($"{plano}/venda",
                new AlterarVendaPlano(false, retirado.VersaoCatalogo)), HttpStatusCode.OK);

            var ofertaCredito = new DadosPacoteCredito(codigo, null, 100, 8.90m, true, null);
            var credito = await Salvar<PacoteCreditoAdministrativo>(cliente.PostAsJsonAsync(creditos, ofertaCredito),
                HttpStatusCode.Created);
            Assert.Equal(credito.PacoteCreditoId,
                Assert.Single((await cliente.GetFromJsonAsync<PacoteCreditoAdministrativo[]>($"{creditos}?id={credito.PacoteCreditoId}"))!).PacoteCreditoId);
            var creditoEditado = await Salvar<PacoteCreditoAdministrativo>(
                cliente.PutAsJsonAsync($"{creditos}/{credito.PacoteCreditoId}", ofertaCredito with
                {
                    VersaoCatalogo = credito.VersaoCatalogo, Ativo = false
                }), HttpStatusCode.OK);
            Assert.False(creditoEditado.Ativo);

            var ofertaEspaco = new CriarPacoteEspaco(codigo, "Espaço de teste", null, 1_073_741_824L, 5.50m, true, true);
            var pacote = await Salvar<PacoteEspacoAdministrativo>(cliente.PostAsJsonAsync(espaco, ofertaEspaco),
                HttpStatusCode.Created);
            await Conferir(cliente.PostAsJsonAsync(espaco, ofertaEspaco), HttpStatusCode.Conflict);
            Assert.Equal(pacote.PacoteEspacoId,
                Assert.Single((await cliente.GetFromJsonAsync<PacoteEspacoAdministrativo[]>($"{espaco}?id={pacote.PacoteEspacoId}"))!).PacoteEspacoId);
            var pacoteEditado = await Salvar<PacoteEspacoAdministrativo>(
                cliente.PutAsJsonAsync($"{espaco}/{pacote.PacoteEspacoId}",
                    new EditarPacoteEspaco(pacote.Nome, "Oferta editada", 7.10m, true, false, pacote.VersaoCatalogo)),
                HttpStatusCode.OK);
            Assert.Equal(pacote.EspacoBytes, pacoteEditado.EspacoBytes);
            Assert.False(pacoteEditado.DisponivelParaVenda);
            Assert.Equal(anterior.DisponivelParaVenda ? 6 : 7, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM admin.AuditoriaAdministrativa
                WHERE AdministradorUsuarioId = {uid} AND Modulo = 'COMERCIAL'
                """).SingleAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Planos SET Nome = {anterior.Nome}, Descricao = {anterior.Descricao},
                    ValorMensal = {anterior.ValorMensal}, OrdemExibicao = {anterior.OrdemExibicao},
                    DisponivelParaVenda = {anterior.DisponivelParaVenda}, DataAlteracao = {dataAnterior}
                WHERE PlanoId = {anterior.PlanoId} AND Nome = {planoEditado.Nome};
                DELETE ia.PacotesCreditos WHERE Nome = {codigo};
                DELETE armazenamento.PacotesEspaco WHERE Codigo = {codigo};
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {admin};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {admin};
                DELETE seguranca.Sessoes WHERE UsuarioId = {uid};
                DELETE usuarios.Credenciais WHERE UsuarioId = {uid};
                DELETE usuarios.Usuarios WHERE UsuarioId = {uid};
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
        var email = $"catalogo-{Guid.NewGuid():N}@parallelme.local";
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
