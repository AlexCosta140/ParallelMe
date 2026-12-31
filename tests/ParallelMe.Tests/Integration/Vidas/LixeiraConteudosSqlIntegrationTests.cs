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

public sealed class LixeiraConteudosSqlIntegrationTests
{
    [Fact]
    public async Task RecuperacaoRestringeAutorVersaoEPrazo()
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
                VALUES ({historia}, {vida}, {autor.UsuarioId}, N'História compartilhada', N'História', 1);
                INSERT memorias.Memorias (MemoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade)
                VALUES ({memoria}, {vida}, {autor.UsuarioId}, N'Memória privada', N'Memória', 2);
                """);

            var raiz = $"/api/vidas/{vida}";
            foreach (var (tipo, id) in new[] { ("historias", historia), ("memorias", memoria) })
            {
                var rota = $"{raiz}/{tipo}/{id}";
                var lixeira = $"{raiz}/{tipo}/lixeira";
                var atual = await dono.GetFromJsonAsync<JsonElement>(rota);
                var versao = atual.GetProperty("versaoRegistro").GetBytesFromBase64();
                await Conferir(editor.DeleteAsync(ComVersao(rota, versao)), HttpStatusCode.NotFound);
                await Conferir(dono.DeleteAsync(ComVersao(rota, versao)), HttpStatusCode.NoContent);
                await Conferir(dono.GetAsync(rota), HttpStatusCode.NotFound);
                await Conferir(editor.GetAsync($"{lixeira}/{id}"), HttpStatusCode.NotFound);
                var excluido = Assert.Single((await dono.GetFromJsonAsync<ConteudoNaLixeira[]>(lixeira))!);
                Assert.Equal(id, excluido.ConteudoId);
                var resumo = (await dono.GetFromJsonAsync<ResumoLixeiraConteudos>(raiz + "/lixeira/conteudos/resumo"))!;
                Assert.Equal(1, resumo.Historias + resumo.Memorias);
                var detalhe = (await dono.GetFromJsonAsync<ConteudoNaLixeira>($"{lixeira}/{id}"))!;
                Assert.True(detalhe.RecuperavelAte > detalhe.DataExclusao);
                await Conferir(dono.PutAsJsonAsync($"{lixeira}/{id}", new { versaoRegistro = versao }), HttpStatusCode.Conflict);
                await Conferir(dono.PutAsJsonAsync($"{lixeira}/{id}", new { detalhe.VersaoRegistro }), HttpStatusCode.NoContent);
                await Conferir(dono.GetAsync(rota), HttpStatusCode.OK);
            }
            var memoriaRota = $"{raiz}/memorias/{memoria}";
            var memoriaAtual = await dono.GetFromJsonAsync<JsonElement>(memoriaRota);
            await Conferir(dono.DeleteAsync(ComVersao(memoriaRota, memoriaAtual.GetProperty("versaoRegistro").GetBytesFromBase64())),
                HttpStatusCode.NoContent);
            var caminho = $"{raiz}/memorias/lixeira/{memoria}";
            var recuperavel = (await dono.GetFromJsonAsync<ConteudoNaLixeira>(caminho))!;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE memorias.Memorias SET DataExclusao = DATEADD(day, -31, SYSUTCDATETIME()),
                    ExclusaoDefinitivaPrevistaEm = DATEADD(day, -1, SYSUTCDATETIME()) WHERE MemoriaId = {memoria};
                """);
            await Conferir(dono.GetAsync(caminho), HttpStatusCode.NotFound);
            await Conferir(dono.PutAsJsonAsync(caminho, new { recuperavel.VersaoRegistro }), HttpStatusCode.NotFound);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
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
