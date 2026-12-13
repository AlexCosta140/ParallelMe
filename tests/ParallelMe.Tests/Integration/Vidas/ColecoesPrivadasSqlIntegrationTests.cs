using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class ColecoesPrivadasSqlIntegrationTests
{
    [Fact]
    public async Task ColecaoPrivadaNuncaAmpliaAVisibilidadeDosItens()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var outro = NovoUsuario();
        var vida = Guid.NewGuid();
        var historia = Guid.NewGuid();
        var memoria = Guid.NewGuid();
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var dono = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var editor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(autor, outro, new Vida { VidaId = vida, Nome = "Simulação", StatusVida = StatusVidaEnum.Ativa,
                DataCriacao = DateTime.UtcNow });
            await db.SaveChangesAsync();
            var sessaoDono = Sessao.Criar(autor.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoEditor = Sessao.Criar(outro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoDono, sessaoEditor,
                new ParticipanteVida { ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = autor.UsuarioId,
                    Papel = PapelParticipanteVidaEnum.Proprietario, DataEntrada = DateTime.UtcNow },
                new ParticipanteVida { ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = outro.UsuarioId,
                    Papel = PapelParticipanteVidaEnum.Editor, DataEntrada = DateTime.UtcNow });
            await db.SaveChangesAsync();
            Autenticar(dono, sessaoDono);
            Autenticar(editor, sessaoEditor);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Historias (HistoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade)
                VALUES ({historia}, {vida}, {outro.UsuarioId}, N'História compartilhada', N'História', 1);
                INSERT memorias.Memorias (MemoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade)
                VALUES ({memoria}, {vida}, {autor.UsuarioId}, N'Memória privada', N'Memória', 2);
                """);

            var colecoes = $"/api/vidas/{vida}/colecoes";
            using var criada = await dono.PostAsJsonAsync(colecoes, new { nome = "Leitura" });
            Assert.True(criada.IsSuccessStatusCode, await criada.Content.ReadAsStringAsync());
            var id = (await criada.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("colecaoId").GetGuid();
            var rota = $"{colecoes}/{id}";
            var item = $"{rota}/itens/historia/{historia}";
            var inclusao = $"/api/vidas/{vida}/conteudos/historia/{historia}/colecoes";
            Assert.Single((await dono.GetFromJsonAsync<ColecaoPrivada[]>(colecoes))!);
            Assert.Empty((await editor.GetFromJsonAsync<ColecaoPrivada[]>(colecoes))!);
            await Conferir(editor.GetAsync(rota), HttpStatusCode.NotFound);
            await Conferir(editor.PutAsJsonAsync(item, new { ordem = 2 }), HttpStatusCode.NotFound);
            await Conferir(dono.PutAsJsonAsync(item, new { ordem = 2 }), HttpStatusCode.NoContent);
            await Conferir(dono.PutAsJsonAsync(item, new { ordem = 0 }), HttpStatusCode.NoContent);
            await Conferir(dono.PutAsJsonAsync($"{rota}/itens/memoria/{memoria}", new { ordem = 1 }), HttpStatusCode.NoContent);
            Assert.Equal(0, (await dono.GetFromJsonAsync<ItemColecaoPrivada>(item))!.Ordem);
            Assert.Equal(2, (await dono.GetFromJsonAsync<ItemColecaoPrivada[]>($"{rota}/itens"))!.Length);
            Assert.Equal(id, Assert.Single((await dono.GetFromJsonAsync<ColecaoPrivada[]>(inclusao))!).ColecaoId);

            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE vidas.Historias SET Visibilidade = 2 WHERE HistoriaId = {historia}");
            await Conferir(dono.GetAsync(item), HttpStatusCode.NotFound);
            await Conferir(dono.GetAsync(inclusao), HttpStatusCode.NotFound);
            Assert.Equal(memoria, Assert.Single((await dono.GetFromJsonAsync<ItemColecaoPrivada[]>($"{rota}/itens"))!).ConteudoId);
            await Conferir(dono.DeleteAsync(item), HttpStatusCode.NoContent);

            var antes = (await dono.GetFromJsonAsync<ColecaoPrivada>(rota))!;
            await Conferir(dono.PutAsJsonAsync(rota, new { nome = "Revisada", antes.Versao }), HttpStatusCode.NoContent);
            await Conferir(dono.DeleteAsync(ComVersao(rota, antes.Versao)), HttpStatusCode.Conflict);
            var atual = (await dono.GetFromJsonAsync<ColecaoPrivada>(rota))!;
            await Conferir(dono.DeleteAsync(ComVersao(rota, atual.Versao)), HttpStatusCode.NoContent);
            await Conferir(dono.GetAsync(rota), HttpStatusCode.NotFound);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.ColecoesPrivadas WHERE VidaId = {vida};
                DELETE memorias.Memorias WHERE MemoriaId = {memoria};
                DELETE vidas.Historias WHERE HistoriaId = {historia};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }

    private static string ComVersao(string rota, byte[] versao) =>
        rota + "?versao=" + Uri.EscapeDataString(Convert.ToBase64String(versao));

    private static async Task Conferir(Task<HttpResponseMessage> tarefa, HttpStatusCode status)
    {
        using var resposta = await tarefa;
        Assert.True(resposta.StatusCode == status,
            $"Esperado {status}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }
}
