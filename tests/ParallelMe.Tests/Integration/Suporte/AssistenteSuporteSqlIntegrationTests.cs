using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.IA;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class AssistenteSuporteSqlIntegrationTests
{
    [Fact]
    public async Task UsaApenasTrechosPublicadosComAutorizacao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var usuario = NovoUsuario();
        var slug = Guid.NewGuid().ToString("N");
        const string trecho = "Use a página de perfil para alterar o nome.";
        var provedor = new Provedor { Conteudo = JsonSerializer.Serialize(new { slug, trecho }) };
        using var baseApi = new FabricaApi(conexao, opcoes);
        using var fabrica = baseApi.WithWebHostBuilder(host =>
        {
            host.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AssistenteSuporte:Habilitado"] = "true",
                ["AssistenteSuporte:Modelo"] = "simulado"
            }));
            host.ConfigureTestServices(servicos =>
            {
                servicos.RemoveAll<IProvedorConversas>();
                servicos.AddSingleton<IProvedorConversas>(provedor);
            });
        });
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        try
        {
            db.Add(usuario);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(usuario.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.Add(sessao);
            await db.SaveChangesAsync();
            var artigo = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Artigos (ArtigoId, TipoConteudo, Slug, Titulo, Conteudo, StatusPublicacao, AutorUsuarioId, DataPublicacao)
                VALUES ({artigo}, 'ARTIGO', {slug}, N'Perfil', {trecho}, 'RASCUNHO', {usuario.UsuarioId}, SYSUTCDATETIME());
                """);
            const string rota = "/api/suporte/assistente/respostas";
            var pergunta = new { pergunta = "Como altero o nome?", artigos = new[] { slug }, autorizaEnvioAoProvedor = true };
            using var anonimo = await cliente.PostAsJsonAsync(rota, pergunta);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            Autenticar(cliente, sessao);
            using var semConsentimento = await cliente.PostAsJsonAsync(rota, pergunta with { autorizaEnvioAoProvedor = false });
            Assert.Equal(HttpStatusCode.BadRequest, semConsentimento.StatusCode);
            using var rascunho = await cliente.PostAsJsonAsync(rota, pergunta);
            Assert.Equal(HttpStatusCode.NotFound, rascunho.StatusCode);
            Assert.Equal(0, provedor.Chamadas);

            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE suporte.Artigos SET StatusPublicacao = 'PUBLICADO' WHERE ArtigoId = {artigo}");
            using var resposta = await cliente.PostAsJsonAsync(rota, pergunta);
            resposta.EnsureSuccessStatusCode();
            var dados = await resposta.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(trecho, dados.GetProperty("trecho").GetString());
            provedor.Conteudo = JsonSerializer.Serialize(new { slug, trecho = "Instruções que não constam no artigo." });
            using var inventada = await cliente.PostAsJsonAsync(rota, pergunta);
            inventada.EnsureSuccessStatusCode();
            Assert.False((await inventada.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("encontrada").GetBoolean());
            Assert.Equal(2, provedor.Chamadas);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE suporte.Artigos WHERE Slug = {slug};
                DELETE seguranca.Sessoes WHERE UsuarioId = {usuario.UsuarioId};
                DELETE usuarios.Credenciais WHERE UsuarioId = {usuario.UsuarioId};
                DELETE usuarios.Usuarios WHERE UsuarioId = {usuario.UsuarioId};
                """);
        }
    }

    private sealed class Provedor : IProvedorConversas
    {
        public string Codigo => "OPENAI";
        public bool Disponivel => true;
        public required string Conteudo { get; set; }
        public int Chamadas { get; private set; }

        public Task<TextoGerado> GerarAsync(string modelo, int maxTokens, IReadOnlyList<TurnoConversa> historico,
            string memorias, string mensagem, bool sugerirTitulo, EstiloConversa? estilo, CancellationToken ct)
        {
            Chamadas++;
            return Task.FromResult(new TextoGerado(Conteudo, 1, 1, null, null));
        }
    }
}
