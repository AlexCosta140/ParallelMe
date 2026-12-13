using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class CatalogoLojasSqlIntegrationTests
{
    [Fact]
    public async Task PublicaSomenteProdutosAtivosEProtegeMutacoes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var cliente = NovoUsuario();
        var administrador = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        var codigo = Guid.NewGuid().ToString("N");
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var supervisor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var aplicativo = $"br.parallelme.teste.{codigo}";
        var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "A");
        try
        {
            db.AddRange(operador, cliente);
            await db.SaveChangesAsync();
            var sessaoOperador = Sessao.Criar(operador.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoCliente = Sessao.Criar(cliente.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoOperador, sessaoCliente);
            await db.SaveChangesAsync();
            Autenticar(supervisor, sessaoOperador);
            Autenticar(titular, sessaoCliente);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE assinaturas.Planos SET Ativo = 1, DisponivelParaVenda = 1 WHERE PlanoId = {plano.PlanoId};
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({administrador}, {operador.UsuarioId});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {codigo}, N'Moderador de catálogo');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({administrador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('COMERCIAL.CONSULTAR_CATALOGO','COMERCIAL.GERIR_CATALOGO');
                """);

            const string admin = "/api/admin/comercial/lojas";
            var google = admin + "/GOOGLE_PLAY/produtos";
            var ofertas = $"/api/comercial/lojas/GOOGLE_PLAY/produtos?aplicativo={aplicativo}";
            var produto = new { plano.PlanoId, aplicativo, produto = "paralelo", planoBase = "mensal" };
            using var proibida = await titular.PostAsJsonAsync(google, produto);
            Assert.Equal(HttpStatusCode.Forbidden, proibida.StatusCode);
            using var semBase = await supervisor.PostAsJsonAsync(google, produto with { planoBase = "" });
            Assert.Equal(HttpStatusCode.BadRequest, semBase.StatusCode);
            using var criado = await supervisor.PostAsJsonAsync(google, produto);
            Assert.True(criado.IsSuccessStatusCode, await criado.Content.ReadAsStringAsync());
            var id = (await criado.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("produtoLojaId").GetGuid();
            var rota = $"{admin}/produtos/{id}";
            var anterior = (await supervisor.GetFromJsonAsync<ProdutoLoja>(rota))!;
            Assert.False(anterior.Ativo);
            Assert.Contains((await supervisor.GetFromJsonAsync<ProdutoLoja[]>(google + "?ativo=false"))!, p => p.ProdutoLojaId == id);
            Assert.Empty((await titular.GetFromJsonAsync<OfertaLoja[]>(ofertas))!);
            using var duplicado = await supervisor.PostAsJsonAsync(google, produto);
            Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);
            using var publicada = await supervisor.PutAsJsonAsync(rota + "/publicacao", new { anterior.Versao, ativo = true });
            Assert.Equal(HttpStatusCode.NoContent, publicada.StatusCode);
            var oferta = Assert.Single((await titular.GetFromJsonAsync<OfertaLoja[]>(ofertas))!);
            Assert.Equal("mensal", oferta.PlanoBase);
            Assert.Equal("A", oferta.CodigoPlano);
            using var obsoleta = await supervisor.PutAsJsonAsync(rota + "/publicacao", new { anterior.Versao, ativo = false });
            Assert.Equal(HttpStatusCode.Conflict, obsoleta.StatusCode);
            var vigente = (await supervisor.GetFromJsonAsync<ProdutoLoja>(rota))!;
            using var retirada = await supervisor.PutAsJsonAsync(rota + "/publicacao", new { vigente.Versao, ativo = false });
            Assert.Equal(HttpStatusCode.NoContent, retirada.StatusCode);
            Assert.Empty((await titular.GetFromJsonAsync<OfertaLoja[]>(ofertas))!);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {operador.UsuarioId};
                DELETE assinaturas.ProdutosLojas WHERE Aplicativo = {aplicativo};
                UPDATE assinaturas.Planos SET Ativo = {plano.Ativo}, DisponivelParaVenda = {plano.DisponivelParaVenda}
                WHERE PlanoId = {plano.PlanoId};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {administrador};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {administrador};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({operador.UsuarioId}, {cliente.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({operador.UsuarioId}, {cliente.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({operador.UsuarioId}, {cliente.UsuarioId});
                """);
        }
    }
}
