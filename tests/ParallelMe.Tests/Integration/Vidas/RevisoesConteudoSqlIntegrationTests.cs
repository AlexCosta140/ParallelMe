using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;

using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class RevisoesConteudoSqlIntegrationTests
{
    [Fact]
    public async Task RestauraRevisoesSemPublicarDadosPrivados()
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
                INSERT vidas.Historias (HistoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade, Classificacao)
                VALUES ({historia}, {vida}, {autor.UsuarioId}, N'Atual', N'Conteúdo atual', 1, 1);
                INSERT memorias.Memorias (MemoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade, Classificacao)
                VALUES ({memoria}, {vida}, {autor.UsuarioId}, N'Atual', N'Conteúdo atual', 1, 1);
                INSERT vidas.HistoriasHistorico (HistoriaId, Versao, Titulo, Conteudo, Visibilidade, Classificacao, AlteradoPorUsuarioId)
                VALUES ({historia}, 1, N'Anterior', N'Conteúdo privado', 2, 1, {autor.UsuarioId});
                INSERT memorias.MemoriaHistorico (MemoriaId, Versao, Titulo, Conteudo, Visibilidade, Importancia,
                    Origem, Classificacao, AlteradoPorUsuarioId)
                VALUES ({memoria}, 1, N'Anterior', N'Conteúdo privado', 2, 3, 1, 1, {autor.UsuarioId});
                """);

            var historiaRota = $"/api/vidas/{vida}/historias/{historia}";
            var memoriaRota = $"/api/vidas/{vida}/memorias/{memoria}";
            foreach (var rota in new[] { historiaRota, memoriaRota })
            {
                var revisao = rota + "/historico/1";
                await Conferir(editor.GetAsync(revisao), HttpStatusCode.NotFound);
                await Conferir(editor.GetAsync(revisao + "/comparacao"), HttpStatusCode.NotFound);
                var anterior = await dono.GetFromJsonAsync<JsonElement>(revisao);
                Assert.Equal("Conteúdo privado", anterior.GetProperty("conteudo").GetString());
                var comparacao = await dono.GetFromJsonAsync<JsonElement>(revisao + "/comparacao");
                Assert.Contains(comparacao.GetProperty("camposAlterados").EnumerateArray(), x => x.GetString() == "conteudo");
                var atual = await dono.GetFromJsonAsync<JsonElement>(rota);
                var dados = new { versaoRegistro = atual.GetProperty("versaoRegistro").GetString() };
                await Conferir(dono.PostAsJsonAsync(revisao + "/restauracao", dados), HttpStatusCode.NoContent);
                await Conferir(dono.PostAsJsonAsync(revisao + "/restauracao", dados), HttpStatusCode.Conflict);
                await Conferir(editor.GetAsync(rota), HttpStatusCode.NotFound);
                var restaurada = await dono.GetFromJsonAsync<JsonElement>(rota);
                Assert.Equal("Conteúdo privado", restaurada.GetProperty("conteudo").GetString());
                Assert.Equal(2, restaurada.GetProperty("visibilidade").GetInt32());
                Assert.Equal("Conteúdo atual", (await dono.GetFromJsonAsync<JsonElement>(rota + "/historico/2"))
                    .GetProperty("conteudo").GetString());
            }
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE memorias.MemoriaHistorico WHERE MemoriaId = {memoria};
                DELETE memorias.Memorias WHERE MemoriaId = {memoria};
                DELETE vidas.HistoriasHistorico WHERE HistoriaId = {historia};
                DELETE vidas.Historias WHERE HistoriaId = {historia};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> tarefa, HttpStatusCode status)
    {
        using var resposta = await tarefa;
        Assert.True(resposta.StatusCode == status,
            $"Esperado {status}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }
}
