using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Admin;

public sealed class ComponentesStatusSqlIntegrationTests
{
    [Fact]
    public async Task ComponenteRefleteSomenteIncidentesPublicadosEAtivos()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var administrador = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        var id = Guid.NewGuid();
        var codigo = perfil.ToString("N");
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var supervisor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var publico = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string admin = "/api/admin/sistema/incidentes";
        var rota = $"{admin}/{id}";

        try
        {
            db.Add(operador);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(operador.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            Autenticar(supervisor, sessao);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({administrador}, {operador.UsuarioId});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {codigo}, N'Operador de incidentes');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({administrador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes
                WHERE Codigo IN ('SISTEMA.CONSULTAR_MANUTENCOES','SISTEMA.GERIR_MANUTENCOES');
                """);

            const string catalogo = "/api/admin/sistema/componentes-status";
            const string publicados = "/api/status/componentes";
            await Conferir(publico.GetAsync(catalogo), HttpStatusCode.Unauthorized);
            using var criacao = await supervisor.PostAsJsonAsync(catalogo, new { slug = codigo, nome = "Serviço teste", ordem = 0 });
            Assert.Equal(HttpStatusCode.Created, criacao.StatusCode);
            var componente = (await criacao.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("componenteId").GetGuid();
            var componenteAdmin = $"{catalogo}/{componente}";
            var componentePublico = $"{publicados}/{codigo}";
            Assert.Contains((await supervisor.GetFromJsonAsync<ComponenteStatus[]>(catalogo))!, c => c.ComponenteId == componente);
            Assert.Contains((await publico.GetFromJsonAsync<ComponentePublico[]>(publicados))!, c => c.Slug == codigo);
            Assert.Equal(0, (await publico.GetFromJsonAsync<ComponentePublico>(componentePublico))!.ImpactoAtual);

            await Conferir(supervisor.PostAsJsonAsync(admin, new { incidenteId = id, titulo = "Instabilidade", impacto = "GRAVE" }),
                HttpStatusCode.Created);
            var vinculos = rota + "/componentes";
            await Conferir(supervisor.PutAsync($"{vinculos}/{componente}", null), HttpStatusCode.NoContent);
            Assert.Single((await supervisor.GetFromJsonAsync<ComponenteStatus[]>(vinculos))!);
            Assert.Empty((await publico.GetFromJsonAsync<IncidentePublico[]>($"{componentePublico}/incidentes"))!);
            var rascunho = (await supervisor.GetFromJsonAsync<IncidenteAdmin>(rota))!;
            var publicado = await Ler<IncidenteAdmin>(supervisor.PostAsJsonAsync($"{rota}/atualizacoes", new
            {
                rascunho.VersaoRegistro, estado = "INVESTIGANDO", mensagem = "Investigando"
            }));
            Assert.Equal(3, (await publico.GetFromJsonAsync<ComponentePublico>(componentePublico))!.ImpactoAtual);
            Assert.Equal(id, Assert.Single((await publico.GetFromJsonAsync<IncidentePublico[]>($"{componentePublico}/incidentes"))!).IncidenteId);
            await Conferir(supervisor.DeleteAsync($"{vinculos}/{componente}"), HttpStatusCode.NoContent);
            Assert.Equal(0, (await publico.GetFromJsonAsync<ComponentePublico>(componentePublico))!.ImpactoAtual);
            await Conferir(supervisor.PutAsync($"{vinculos}/{componente}", null), HttpStatusCode.NoContent);
            await Ler<IncidenteAdmin>(supervisor.PostAsJsonAsync($"{rota}/atualizacoes", new
            {
                publicado.VersaoRegistro, estado = "RESOLVIDO", mensagem = "Resolvido"
            }));
            Assert.Equal(0, (await publico.GetFromJsonAsync<ComponentePublico>(componentePublico))!.ImpactoAtual);
            Assert.Single((await publico.GetFromJsonAsync<IncidentePublico[]>($"{componentePublico}/incidentes?incluirResolvidos=true"))!);
            var atual = (await supervisor.GetFromJsonAsync<ComponenteStatus>(componenteAdmin))!;
            await Conferir(supervisor.PutAsJsonAsync(componenteAdmin, new { atual.Nome, atual.Ordem, ativo = false, atual.VersaoRegistro }),
                HttpStatusCode.NoContent);
            await Conferir(publico.GetAsync(componentePublico), HttpStatusCode.NotFound);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {operador.UsuarioId};
                DELETE admin.IncidentesPublicos WHERE IncidenteId = {id};
                DELETE admin.ComponentesStatus WHERE Slug = {codigo};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {administrador};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {administrador};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE seguranca.Sessoes WHERE UsuarioId = {operador.UsuarioId};
                DELETE usuarios.Credenciais WHERE UsuarioId = {operador.UsuarioId};
                DELETE usuarios.Usuarios WHERE UsuarioId = {operador.UsuarioId};
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<T> Ler<T>(Task<HttpResponseMessage> chamada)
    {
        using var resposta = await chamada;
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return Assert.IsType<T>(await resposta.Content.ReadFromJsonAsync<T>());
    }
}
