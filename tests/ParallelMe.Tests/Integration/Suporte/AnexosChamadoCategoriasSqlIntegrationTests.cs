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
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Suporte;
using ParallelMe.Application.DTOs.Vidas;
using apiParallelMe.Controllers;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class AnexosChamadoCategoriasSqlIntegrationTests
{
    private const string Issuer = "ParallelMe.Tests";
    private static readonly byte[] Chave = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();

    [Fact]
    public async Task RotasProtegemAnexosInternosEAuditamCategoriasComControleDeVersao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var solicitante = NovoUsuario();
        var uid = operador.UsuarioId;
        var dono = solicitante.UsuarioId;
        var perfil = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var chamado = Guid.NewGuid();
        var vida = Guid.NewGuid();
        var mensagem = Guid.NewGuid();
        var publico = Guid.NewGuid();
        var interno = Guid.NewGuid();
        var nome = $"Teste {Guid.NewGuid():N}";
        var editado = $"{nome} edição";
        var clienteRota = $"/api/suporte/chamados/{chamado}/anexos";
        var suporteRota = $"/api/admin/suporte/chamados/{chamado}/anexos";
        const string categorias = "/api/admin/vidas/categorias";

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var suporte = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(operador, solicitante);
            await db.SaveChangesAsync();
            var sessaoSuporte = Sessao.Criar(uid, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoCliente = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoSuporte, sessaoCliente);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({admin}, {uid});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Suporte de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({admin}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('SUPORTE.ATENDER', 'VIDAS.GERIR_CATEGORIAS_PADRAO');
                INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId, Assunto, DescricaoInicial)
                SELECT {chamado}, {dono}, (SELECT MIN(CategoriaSuporteId) FROM suporte.Categorias), StatusChamadoId, N'Teste', N'Teste'
                FROM suporte.StatusChamado WHERE Codigo = 'ABERTO';
                INSERT suporte.MensagensChamado (MensagemChamadoId, ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna)
                VALUES ({mensagem}, {chamado}, {uid}, 'SUPORTE', N'Nota de teste', 1);
                """);

            await Conferir(cliente.GetAsync(clienteRota), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessaoCliente);
            Autenticar(suporte, sessaoSuporte);
            await Conferir(cliente.GetAsync(suporteRota), HttpStatusCode.Forbidden);
            await Conferir(suporte.GetAsync(clienteRota), HttpStatusCode.NotFound);
            await Conferir(cliente.GetAsync(categorias), HttpStatusCode.Forbidden);

            await Enviar(cliente, $"{clienteRota}/{publico}", [1, 2, 3], HttpStatusCode.NoContent);
            await Enviar(cliente, $"{clienteRota}/{publico}", [1, 2, 3], HttpStatusCode.NoContent);
            await Enviar(cliente, $"{clienteRota}/{publico}", [3, 2, 1], HttpStatusCode.Conflict);
            await Enviar(cliente, $"{clienteRota}/{Guid.NewGuid()}", [1], HttpStatusCode.NotFound, mensagem);
            await Enviar(suporte, $"{suporteRota}/{interno}", [4, 5, 6], HttpStatusCode.NoContent, mensagem);
            Assert.Equal(publico, Assert.Single((await cliente.GetFromJsonAsync<AnexoChamado[]>(clienteRota))!).AnexoChamadoId);
            var listaSuporte = await suporte.GetFromJsonAsync<AnexoChamado[]>(suporteRota);
            Assert.Contains(listaSuporte!, a => a.AnexoChamadoId == interno && a.NotaInterna);
            await Conferir(cliente.GetAsync($"{clienteRota}/{interno}"), HttpStatusCode.NotFound);
            await Conferir(suporte.GetAsync($"{clienteRota}/{publico}"), HttpStatusCode.NotFound);
            Assert.Equal(new byte[] { 1, 2, 3 }, await cliente.GetByteArrayAsync($"{clienteRota}/{publico}"));
            using var download = await suporte.GetAsync($"{suporteRota}/{interno}");
            download.EnsureSuccessStatusCode();
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal(new byte[] { 4, 5, 6 }, await download.Content.ReadAsByteArrayAsync());
            Assert.Equal(2, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM suporte.HistoricoChamado WHERE ChamadoId = {chamado} AND TipoEvento = 'ANEXO'
                """).SingleAsync());

            var dados = new CategoriaVidaRequest { Nome = nome, Cor = "#abcdef" };
            var categoria = await Salvar<CategoriaPadrao>(suporte.PostAsJsonAsync(categorias, dados), HttpStatusCode.Created);
            Assert.Equal("#ABCDEF", categoria.Cor);
            await Conferir(suporte.PostAsJsonAsync(categorias, dados), HttpStatusCode.Conflict);
            var rota = $"{categorias}/{categoria.CategoriaVidaId}";
            var alteracao = new CategoriasPadraoVidaController.EdicaoCategoria(dados with { Nome = editado }, categoria.VersaoGestao);
            var nova = await Salvar<CategoriaPadrao>(suporte.PutAsJsonAsync(rota, alteracao), HttpStatusCode.OK);
            await Conferir(suporte.PutAsJsonAsync(rota, alteracao), HttpStatusCode.Conflict);
            Assert.Contains((await cliente.GetFromJsonAsync<CategoriaVidaResponse[]>("/api/vidas/categorias"))!,
                c => c.CategoriaVidaId == categoria.CategoriaVidaId && c.Nome == editado);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome, CategoriaVidaId)
                VALUES ({vida}, N'Vida de teste', {categoria.CategoriaVidaId})
                """);
            var desativada = await Salvar<CategoriaPadrao>(suporte.PutAsJsonAsync($"{rota}/ativacao",
                new CategoriasPadraoVidaController.AtivacaoCategoria(false, nova.VersaoGestao)), HttpStatusCode.OK);
            Assert.False(desativada.Ativa);
            Assert.Equal(categoria.CategoriaVidaId, await db.Database.SqlQuery<Guid>($"""
                SELECT CategoriaVidaId AS [Value] FROM vidas.Vidas WHERE VidaId = {vida}
                """).SingleAsync());
            Assert.DoesNotContain((await cliente.GetFromJsonAsync<CategoriaVidaResponse[]>("/api/vidas/categorias"))!,
                c => c.CategoriaVidaId == categoria.CategoriaVidaId);
            Assert.False(Assert.Single((await suporte.GetFromJsonAsync<CategoriaPadrao[]>(
                $"{categorias}?id={categoria.CategoriaVidaId}"))!).Ativa);

            Assert.Equal(3, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM admin.AuditoriaAdministrativa
                WHERE AdministradorUsuarioId = {uid} AND Entidade = 'CATEGORIA_PADRAO'
                """).SingleAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE b FROM suporte.ConteudosAnexosChamado b JOIN suporte.AnexosChamado a
                    ON a.AnexoChamadoId = b.AnexoChamadoId WHERE a.ChamadoId = {chamado};
                DELETE suporte.AnexosChamado WHERE ChamadoId = {chamado};
                DELETE suporte.HistoricoChamado WHERE ChamadoId = {chamado};
                DELETE suporte.MensagensChamado WHERE ChamadoId = {chamado};
                DELETE suporte.Chamados WHERE ChamadoId = {chamado};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE vidas.CategoriasVida WHERE Nome IN ({nome}, {editado}) AND UsuarioId IS NULL;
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

    private static async Task Enviar(HttpClient cliente, string rota, byte[] dados, HttpStatusCode esperado, Guid? mensagem = null)
    {
        using var formulario = new MultipartFormDataContent();
        formulario.Add(new ByteArrayContent(dados), "arquivo", "evidencia.txt");
        if (mensagem.HasValue)
            formulario.Add(new StringContent(mensagem.Value.ToString("D")), "mensagemId");
        await Conferir(cliente.PutAsync(rota, formulario), esperado);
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
        var email = $"suporte-categorias-{Guid.NewGuid():N}@parallelme.local";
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
