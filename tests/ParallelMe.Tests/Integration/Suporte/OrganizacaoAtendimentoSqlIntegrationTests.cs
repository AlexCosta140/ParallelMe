using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class OrganizacaoAtendimentoSqlIntegrationTests
{
    [Fact]
    public async Task OrganizaChamadosEModelosComAcessoAdministrativo()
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
        var chamado = Guid.NewGuid();
        var codigo = Guid.NewGuid().ToString("N");
        short categoria = 0;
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
                INSERT suporte.Categorias (Codigo, Nome) VALUES ({codigo}, N'Categoria para prazo');
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({administrador}, {operador.UsuarioId});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {codigo}, N'Supervisor de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({administrador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo IN ('SUPORTE.ATENDER','SUPORTE.GERIR_FILA');
                """);
            categoria = await db.Database.SqlQuery<short>($"SELECT CategoriaSuporteId AS [Value] FROM suporte.Categorias WHERE Codigo = {codigo}").SingleAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId,
                    Assunto, DescricaoInicial)
                SELECT {chamado}, {cliente.UsuarioId}, {categoria}, StatusChamadoId, N'Teste', N'Organização'
                FROM suporte.StatusChamado WHERE Codigo = 'ABERTO';
                """);
            const string admin = "/api/admin/suporte";
            var etiquetas = admin + "/etiquetas";
            var modelos = admin + "/modelos-resposta";
            await Conferir(titular.GetAsync(etiquetas), HttpStatusCode.Forbidden);
            using var criacao = await supervisor.PostAsJsonAsync(etiquetas, new { nome = codigo });
            Assert.Equal(HttpStatusCode.Created, criacao.StatusCode);
            var id = (await criacao.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("etiquetaId").GetGuid();
            var etiqueta = $"{etiquetas}/{id}";
            Assert.Equal(id, Assert.Single((await supervisor.GetFromJsonAsync<EtiquetaSuporte[]>($"{etiquetas}?termo={codigo}"))!).EtiquetaId);
            var atual = (await supervisor.GetFromJsonAsync<EtiquetaSuporte>(etiqueta))!;
            var vinculos = $"{admin}/chamados/{chamado}/etiquetas";
            await Conferir(supervisor.PutAsync($"{vinculos}/{id}", null), HttpStatusCode.NoContent);
            Assert.Equal(id, Assert.Single((await supervisor.GetFromJsonAsync<EtiquetaSuporte[]>(vinculos))!).EtiquetaId);
            Assert.Equal(chamado, Assert.Single((await supervisor.GetFromJsonAsync<ChamadoEtiquetado[]>($"{etiqueta}/chamados"))!).ChamadoId);
            await Conferir(supervisor.PutAsJsonAsync(etiqueta, new { nome = codigo, atual.VersaoRegistro, ativa = false }),
                HttpStatusCode.NoContent);
            await Conferir(supervisor.GetAsync(etiqueta), HttpStatusCode.NotFound);
            await Conferir(supervisor.PutAsync($"{vinculos}/{id}", null), HttpStatusCode.NotFound);
            await Conferir(supervisor.DeleteAsync($"{vinculos}/{id}"), HttpStatusCode.NoContent);
            Assert.Empty((await supervisor.GetFromJsonAsync<EtiquetaSuporte[]>(vinculos))!);

            using var criacaoModelo = await supervisor.PostAsJsonAsync(modelos, new { titulo = codigo, texto = "Resposta sugerida" });
            Assert.Equal(HttpStatusCode.Created, criacaoModelo.StatusCode);
            var modeloId = (await criacaoModelo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("modeloId").GetGuid();
            var rota = $"{modelos}/{modeloId}";
            Assert.Single((await supervisor.GetFromJsonAsync<ModeloRespostaSuporte[]>($"{modelos}?termo={codigo}"))!);
            var modelo = (await supervisor.GetFromJsonAsync<ModeloRespostaSuporte>(rota))!;
            await Conferir(supervisor.PutAsJsonAsync(rota, new { modelo.Titulo, texto = "Texto revisado", ativo = false, modelo.VersaoRegistro }),
                HttpStatusCode.NoContent);
            await Conferir(supervisor.PutAsJsonAsync(rota, new { modelo.Titulo, modelo.Texto, ativo = true, modelo.VersaoRegistro }),
                HttpStatusCode.Conflict);
            Assert.Equal("Texto revisado", (await supervisor.GetFromJsonAsync<ModeloRespostaSuporte>(rota + "?incluirInativos=true"))!.Texto);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {operador.UsuarioId};
                DELETE suporte.Chamados WHERE ChamadoId = {chamado};
                DELETE suporte.Etiquetas WHERE Nome = {codigo};
                DELETE suporte.ModelosResposta WHERE Titulo = {codigo};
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
