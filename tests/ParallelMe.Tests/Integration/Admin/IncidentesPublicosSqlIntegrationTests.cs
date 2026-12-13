using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Admin;

public sealed class IncidentesPublicosSqlIntegrationTests
{
    [Fact]
    public async Task PublicaSomenteIncidentesComAtualizacaoEProtegeDadosInternos()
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
        const string status = "/api/status/incidentes";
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

            await Conferir(publico.GetAsync(admin), HttpStatusCode.Unauthorized);
            await Conferir(supervisor.PostAsJsonAsync(admin, new { incidenteId = id, titulo = "Instabilidade", impacto = "PARCIAL" }),
                HttpStatusCode.Created);
            Assert.Contains((await supervisor.GetFromJsonAsync<IncidenteAdmin[]>($"{admin}?estado=RASCUNHO"))!, item => item.IncidenteId == id);
            var rascunho = (await supervisor.GetFromJsonAsync<IncidenteAdmin>(rota))!;
            await Conferir(publico.GetAsync($"{status}/{id}"), HttpStatusCode.NotFound);
            var editado = await Ler<IncidenteAdmin>(supervisor.PutAsJsonAsync(rota, new
            {
                rascunho.VersaoRegistro, titulo = "Instabilidade no envio", impacto = "PARCIAL"
            }));
            await Conferir(supervisor.PostAsJsonAsync($"{rota}/atualizacoes", new
            {
                editado.VersaoRegistro, estado = "RESOLVIDO", mensagem = "Sem publicação"
            }), HttpStatusCode.Conflict);
            var publicado = await Ler<IncidenteAdmin>(supervisor.PostAsJsonAsync($"{rota}/atualizacoes", new
            {
                editado.VersaoRegistro, estado = "INVESTIGANDO", mensagem = "Investigação iniciada"
            }));
            Assert.Contains((await publico.GetFromJsonAsync<IncidentePublico[]>(status))!, item => item.IncidenteId == id);
            var detalhe = (await publico.GetFromJsonAsync<DetalheIncidentePublico>($"{status}/{id}"))!;
            Assert.Equal("Investigação iniciada", Assert.Single(detalhe.Atualizacoes).Mensagem);
            var json = await publico.GetStringAsync($"{status}/{id}");
            Assert.DoesNotContain("criadoPor", json);
            Assert.DoesNotContain("versaoRegistro", json);
            Assert.True((await publico.GetFromJsonAsync<ResumoIncidentes>($"{status}/resumo"))!.Parciais > 0);
            await Ler<IncidenteAdmin>(supervisor.PostAsJsonAsync($"{rota}/atualizacoes", new
            {
                publicado.VersaoRegistro, estado = "RESOLVIDO", mensagem = "Serviço restaurado"
            }));
            Assert.DoesNotContain((await publico.GetFromJsonAsync<IncidentePublico[]>(status))!, item => item.IncidenteId == id);
            Assert.Contains((await publico.GetFromJsonAsync<IncidentePublico[]>($"{status}?incluirResolvidos=true"))!, item => item.IncidenteId == id);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {operador.UsuarioId};
                DELETE admin.IncidentesPublicos WHERE IncidenteId = {id};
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
