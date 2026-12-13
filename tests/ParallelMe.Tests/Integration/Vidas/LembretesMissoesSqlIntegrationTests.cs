using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class LembretesMissoesSqlIntegrationTests
{
    [Fact]
    public async Task AgendaReagendaCancelaEEntregaUmaVez()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var titular = NovoUsuario();
        var outro = NovoUsuario();
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var visitante = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var missao = Guid.NewGuid();
        var raiz = $"/api/missoes/{missao}";
        var agenda = raiz + "/lembretes";

        try
        {
            db.AddRange(titular, outro);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(titular.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOutro = Sessao.Criar(outro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoOutro);
            await db.SaveChangesAsync();
            Autenticar(cliente, sessao);
            Autenticar(visitante, sessaoOutro);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT usuarios.MissoesReais (MissaoId, UsuarioId, Titulo, AcaoPlanejada)
                VALUES ({missao}, {titular.UsuarioId}, N'Missão', N'Pesquisar');
                """);

            var futuro = DateTimeOffset.UtcNow.AddHours(3);
            using var criada = await cliente.PostAsJsonAsync(agenda, new { agendadoEm = futuro });
            Assert.True(criada.IsSuccessStatusCode, await criada.Content.ReadAsStringAsync());
            var id = (await criada.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("lembreteId").GetGuid();
            var item = $"{agenda}/{id}";
            await Conferir(visitante.GetAsync(item), HttpStatusCode.NotFound);
            var original = Assert.Single((await cliente.GetFromJsonAsync<LembreteMissao[]>(agenda))!);
            Assert.Equal(id, Assert.Single((await cliente.GetFromJsonAsync<LembreteMissao[]>("/api/missoes/lembretes/proximos"))!).LembreteId);
            await Conferir(cliente.PutAsJsonAsync(item, new { agendadoEm = futuro.AddHours(1), original.Versao }), HttpStatusCode.NoContent);
            await Conferir(cliente.DeleteAsync(item + "?versao=" + Versao(original.Versao)), HttpStatusCode.Conflict);
            var clock = new RelogioLembrete(futuro.AddHours(2));
            var repo = new LembretesMissoes(db, clock);
            var pendente = Assert.Single(await repo.VencidosAsync(default), l => l.LembreteId == id);
            await repo.ProcessarAsync(pendente, default);
            await repo.ProcessarAsync(pendente, default);
            var entregue = (await cliente.GetFromJsonAsync<LembreteMissao>(item))!;
            Assert.Equal("ENTREGUE", entregue.Situacao);
            Assert.Equal(1, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM notificacoes.Notificacoes
                WHERE UsuarioId = {titular.UsuarioId} AND ChaveIdempotencia = {$"missao:lembrete:{id:N}"}
                """).SingleAsync());
            using var segunda = await cliente.PostAsJsonAsync(agenda, new { agendadoEm = futuro });
            Assert.True(segunda.IsSuccessStatusCode, await segunda.Content.ReadAsStringAsync());
            var segundoId = (await segunda.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("lembreteId").GetGuid();
            var segundaRota = $"{agenda}/{segundoId}";
            var outra = (await cliente.GetFromJsonAsync<LembreteMissao>(segundaRota))!;
            await Conferir(cliente.DeleteAsync(segundaRota + "?versao=" + Versao(outra.Versao)), HttpStatusCode.NoContent);
            Assert.Equal("CANCELADO", (await cliente.GetFromJsonAsync<LembreteMissao>(segundaRota))!.Situacao);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE notificacoes.Notificacoes WHERE UsuarioId = {titular.UsuarioId};
                DELETE usuarios.MissoesReais WHERE MissaoId = {missao};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }

    private sealed class RelogioLembrete(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }

    private static string Versao(byte[] versao) => Uri.EscapeDataString(Convert.ToBase64String(versao));

    private static async Task Conferir(Task<HttpResponseMessage> tarefa, HttpStatusCode status)
    {
        using var resposta = await tarefa;
        Assert.True(resposta.StatusCode == status,
            $"Esperado {status}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }
}
