using ParallelMe.Application.DTOs.Suporte;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class CentralAjudaSqlIntegrationTests
{
    [Fact]
    public async Task AdministraCategoriaEBuscaApenasArtigosPublicos()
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
        var codigo = Guid.NewGuid().ToString("N").ToUpperInvariant();
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var supervisor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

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
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({administrador}, {operador.UsuarioId});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {codigo}, N'Moderador de ajuda');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({administrador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SUPORTE.GERIR_CONTEUDO';
                """);

            const string admin = "/api/admin/suporte/categorias";
            await Conferir(titular.GetAsync(admin), HttpStatusCode.Forbidden);
            using var criada = await supervisor.PostAsJsonAsync(admin, new { codigo, nome = "Categoria de teste", ordem = 1 });
            Assert.True(criada.IsSuccessStatusCode, await criada.Content.ReadAsStringAsync());
            var id = (await criada.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("categoriaId").GetInt16();
            var rota = $"{admin}/{id}";
            Assert.Contains((await supervisor.GetFromJsonAsync<CategoriaEditorial[]>(admin + "?ativa=true"))!, c => c.CategoriaId == id);
            var categoria = (await supervisor.GetFromJsonAsync<CategoriaEditorial>(rota))!;
            Assert.Equal(codigo, categoria.Codigo);
            await Conferir(supervisor.PostAsJsonAsync(admin, new { codigo, nome = "Duplicada" }), HttpStatusCode.Conflict);

            var publicado = codigo + "-publicado";
            var relacionado = codigo + "-relacionado";
            var rascunho = codigo + "-rascunho";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Artigos (CategoriaSuporteId, TipoConteudo, Slug, Titulo, Conteudo, StatusPublicacao,
                    AutorUsuarioId, DataPublicacao)
                VALUES ({id}, 'ARTIGO', {publicado}, {codigo}, N'Conteúdo', 'PUBLICADO', {operador.UsuarioId}, SYSUTCDATETIME()),
                    ({id}, 'ARTIGO', {relacionado}, N'Relacionado', N'Outro assunto', 'PUBLICADO', {operador.UsuarioId}, SYSUTCDATETIME()),
                    ({id}, 'ARTIGO', {rascunho}, {codigo}, N'Restrito', 'RASCUNHO', {operador.UsuarioId}, NULL);
                """);

            using var publico = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            var busca = $"/api/suporte/pesquisa-artigos?termo={codigo}";
            Assert.Equal(publicado, Assert.Single((await publico.GetFromJsonAsync<ArtigoResumo[]>(busca))!).Slug);
            var vizinhos = $"/api/suporte/artigos/{publicado}/relacionados";
            Assert.Equal(relacionado, Assert.Single((await publico.GetFromJsonAsync<ArtigoResumo[]>(vizinhos))!).Slug);
            Assert.Equal(2, (await supervisor.GetFromJsonAsync<ImpactoCategoria>($"{rota}/impacto"))!.ArtigosPublicados);

            await Conferir(supervisor.PutAsJsonAsync(rota, new { nome = "Categoria desativada", ordem = 1, ativa = false,
                categoria.VersaoRegistro }), HttpStatusCode.NoContent);
            Assert.Empty((await publico.GetFromJsonAsync<ArtigoResumo[]>(busca))!);
            await Conferir(publico.GetAsync(vizinhos), HttpStatusCode.NotFound);
            await Conferir(supervisor.PutAsJsonAsync(rota, new { nome = "Concorrente", ordem = 1, ativa = true,
                categoria.VersaoRegistro }), HttpStatusCode.Conflict);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {operador.UsuarioId};
                DELETE suporte.Artigos WHERE AutorUsuarioId = {operador.UsuarioId};
                DELETE suporte.Categorias WHERE Codigo = {codigo};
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

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.True(esperado == resposta.StatusCode,
            $"Esperado {esperado}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }
}
