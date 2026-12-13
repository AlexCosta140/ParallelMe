using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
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
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Admin;

public sealed class GestaoAcessoSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task RotasAplicamPermissoesEAuditamSomenteAlteracoesEfetivas()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var alvo = NovoUsuario();
        var superior = NovoUsuario();
        var operadorId = Guid.NewGuid();
        var superiorId = Guid.NewGuid();
        var perfilOperador = Guid.NewGuid();
        var perfilSuperior = Guid.NewGuid();
        var codigo = $"TESTE_{Guid.NewGuid():N}".ToUpperInvariant();
        var uid = operador.UsuarioId;
        var alvoUid = alvo.UsuarioId;
        var superiorUid = superior.UsuarioId;
        var baseApi = "/api/admin/sistema";
        var perfis = $"{baseApi}/perfis";
        var admins = $"{baseApi}/administradores";
        var cadastro = $"{admins}/usuarios/{alvoUid}";
        var nome = new { codigo, nome = "Operação de teste", descricao = "Inicial" };

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var clienteSemAcesso = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.Usuarios.AddRange(operador, alvo, superior);
            await db.SaveChangesAsync();
            var sessaoOperador = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoAlvo = Sessao.Criar(alvoUid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoOperador, sessaoAlvo);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({operadorId}, {uid}), ({superiorId}, {superiorUid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome, Sistema) VALUES
                    ({perfilOperador}, {perfilOperador.ToString("N")}, N'Operador de teste', 1),
                    ({perfilSuperior}, {perfilSuperior.ToString("N")}, N'Superior de teste', 0);
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId)
                VALUES ({operadorId}, {perfilOperador}), ({superiorId}, {perfilSuperior});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfilOperador}, PermissaoId FROM admin.Permissoes WHERE Codigo IN
                    ('SISTEMA.GERIR_PERFIS', 'SISTEMA.CONSULTAR_PERFIS', 'SUPORTE.ATENDER');
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfilSuperior}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SUPORTE.GERIR_CONTEUDO';
                """);

            await Conferir(clienteSemAcesso.PostAsJsonAsync(perfis, nome), HttpStatusCode.Unauthorized);
            Autenticar(clienteSemAcesso, sessaoAlvo);
            await Conferir(clienteSemAcesso.PostAsJsonAsync(perfis, nome), HttpStatusCode.Forbidden);
            Autenticar(cliente, sessaoOperador);
            await Conferir(cliente.PutAsync(cadastro, null), HttpStatusCode.Forbidden);
            await Conferir(cliente.PostAsJsonAsync(perfis, new { codigo = "código inválido", nome = "Nome" }), HttpStatusCode.BadRequest);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfilOperador}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SISTEMA.GERIR_ADMINISTRADORES';
                """);

            using var criado = await cliente.PostAsJsonAsync(perfis, nome);
            Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
            var perfilId = (await criado.Content.ReadFromJsonAsync<PerfilCriado>())!.PerfilId;
            var perfil = $"{perfis}/{perfilId}";
            Assert.Equal(perfil, criado.Headers.Location!.AbsolutePath);
            await Conferir(cliente.GetAsync(criado.Headers.Location), HttpStatusCode.OK);
            await Conferir(cliente.PostAsJsonAsync(perfis, nome), HttpStatusCode.Conflict);
            await Conferir(cliente.PutAsJsonAsync(perfil, new { nome = "Novo nome", descricao = "Mudou" }), HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsJsonAsync(perfil, new { nome = "Novo nome", descricao = "Mudou" }), HttpStatusCode.NoContent);
            await Conferir(cliente.DeleteAsync($"{perfis}/{perfilOperador}/ativacao"), HttpStatusCode.Forbidden);
            await Conferir(cliente.DeleteAsync($"{perfis}/{Guid.NewGuid()}/ativacao"), HttpStatusCode.NotFound);

            var atender = await IdPermissao(db, "SUPORTE.ATENDER");
            var gerirSuporte = await IdPermissao(db, "SUPORTE.GERIR_CONTEUDO");
            var vinculoPermissao = $"{perfil}/permissoes/{atender}";
            await Conferir(cliente.PutAsync($"{perfil}/permissoes/{gerirSuporte}", null), HttpStatusCode.Forbidden);
            await Conferir(cliente.PutAsync(vinculoPermissao, null), HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsync(vinculoPermissao, null), HttpStatusCode.NoContent);
            await Conferir(cliente.DeleteAsync(vinculoPermissao), HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsync(vinculoPermissao, null), HttpStatusCode.NoContent);

            using var cadastrado = await cliente.PutAsync(cadastro, null);
            Assert.Equal(HttpStatusCode.OK, cadastrado.StatusCode);
            var adminId = (await cadastrado.Content.ReadFromJsonAsync<AdministradorCadastrado>())!.AdministradorId;
            var vinculoPerfil = $"{admins}/{adminId}/perfis/{perfilId}";
            var ativacao = $"{perfil}/ativacao";
            await Conferir(cliente.DeleteAsync($"{admins}/{operadorId}/ativacao"), HttpStatusCode.Forbidden);
            await Conferir(cliente.DeleteAsync($"{admins}/{superiorId}/ativacao"), HttpStatusCode.Forbidden);
            await Conferir(cliente.PutAsync($"{admins}/{adminId}/perfis/{perfilSuperior}", null), HttpStatusCode.Forbidden);
            await Conferir(cliente.DeleteAsync(ativacao), HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsync(vinculoPerfil, null), HttpStatusCode.Conflict);
            await Conferir(cliente.PutAsync(ativacao, null), HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsync(vinculoPerfil, null), HttpStatusCode.NoContent);
            Assert.True(await TemPermissao(db, alvoUid));
            await Conferir(cliente.DeleteAsync(vinculoPerfil), HttpStatusCode.NoContent);
            Assert.False(await TemPermissao(db, alvoUid));
            await Conferir(cliente.PutAsync(vinculoPerfil, null), HttpStatusCode.NoContent);
            await Conferir(cliente.DeleteAsync($"{admins}/{adminId}/ativacao"), HttpStatusCode.NoContent);
            Assert.False(await TemPermissao(db, alvoUid));
            await Conferir(cliente.DeleteAsync($"{admins}/{adminId}/ativacao"), HttpStatusCode.NoContent);
            using var reativado = await cliente.PutAsync(cadastro, null);
            Assert.Equal(HttpStatusCode.OK, reativado.StatusCode);
            Assert.Equal(adminId, (await reativado.Content.ReadFromJsonAsync<AdministradorCadastrado>())!.AdministradorId);
            Assert.False(await TemPermissao(db, alvoUid));

            Assert.Equal(13, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid}
                """).SingleAsync());
            var perfilRevogado = db.Database.SqlQuery<Guid>($"""
                SELECT CONVERT(uniqueidentifier, JSON_VALUE(DadosAnteriores, '$.perfis[0].perfilId')) AS [Value]
                FROM admin.AuditoriaAdministrativa
                WHERE AdministradorUsuarioId = {uid} AND Acao = 'REVOGAR_ADMINISTRADOR'
                """);
            Assert.Equal(perfilId, await perfilRevogado.SingleAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {uid};
                DELETE ap FROM admin.AdministradorPerfis ap JOIN admin.Administradores a
                    ON a.AdministradorId = ap.AdministradorId WHERE a.UsuarioId IN ({uid}, {alvoUid}, {superiorUid});
                DELETE pp FROM admin.PerfilPermissoes pp JOIN admin.PerfisAcesso p
                    ON p.PerfilAcessoId = pp.PerfilAcessoId
                    WHERE p.Codigo = {codigo} OR p.PerfilAcessoId IN ({perfilOperador}, {perfilSuperior});
                DELETE admin.PerfisAcesso WHERE Codigo = {codigo} OR PerfilAcessoId IN ({perfilOperador}, {perfilSuperior});
                DELETE admin.Administradores WHERE UsuarioId IN ({uid}, {alvoUid}, {superiorUid});
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({uid}, {alvoUid}, {superiorUid});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({uid}, {alvoUid}, {superiorUid});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({uid}, {alvoUid}, {superiorUid});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static Task<Guid> IdPermissao(ParallelMeDbContext db, string codigo)
        => db.Database.SqlQuery<Guid>($"""
            SELECT PermissaoId AS [Value] FROM admin.Permissoes WHERE Codigo = {codigo}
            """).SingleAsync();

    private static Task<bool> TemPermissao(ParallelMeDbContext db, Guid usuario)
        => db.Database.SqlQuery<int>($"""
            SELECT Permitido AS [Value] FROM admin.PermissaoAtiva({usuario}, 'SUPORTE.ATENDER')
            """).AnyAsync();

    private static Usuario NovoUsuario()
    {
        var email = $"gestao-{Guid.NewGuid():N}@parallelme.local";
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

    private sealed record PerfilCriado(Guid PerfilId);
    private sealed record AdministradorCadastrado(Guid AdministradorId);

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
