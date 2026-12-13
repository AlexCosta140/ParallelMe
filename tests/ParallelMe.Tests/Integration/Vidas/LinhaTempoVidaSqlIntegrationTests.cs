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

public sealed class LinhaTempoVidaSqlIntegrationTests
{
    [Fact]
    public async Task LinhaTempoRespeitaVisibilidadeEPermiteGerirMarcos()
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

            var linha = $"/api/vidas/{vida}/linha-tempo";
            var data = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
            var filtro = $"?de={data.AddDays(-10):yyyy-MM-dd}&ate={data.AddDays(10):yyyy-MM-dd}";
            using var criado = await dono.PostAsJsonAsync(linha + "/marcos", new { titulo = "Marco particular", dataMarco = data });
            Assert.True(criado.IsSuccessStatusCode, await criado.Content.ReadAsStringAsync());
            var id = (await criado.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("marcoId").GetGuid();
            var marco = $"{linha}/marcos/{id}";
            Assert.Equal(id, Assert.Single((await dono.GetFromJsonAsync<MarcoPessoal[]>(linha + "/marcos"))!).MarcoId);
            Assert.Equal(id, Assert.Single((await dono.GetFromJsonAsync<MarcoPessoal[]>(linha + "/marcos/proximos"))!).MarcoId);

            var itens = (await dono.GetFromJsonAsync<ItemLinhaTempo[]>(linha + filtro))!;
            Assert.Equal(3, itens.Length);
            var visiveis = (await editor.GetFromJsonAsync<ItemLinhaTempo[]>(linha + filtro))!;
            Assert.Equal(historia, Assert.Single(visiveis).ItemId);
            var dias = (await dono.GetFromJsonAsync<DiaLinhaTempo[]>(linha + "/dias" + filtro))!;
            Assert.Equal(3, dias.Sum(d => d.Total));
            await Conferir(editor.GetAsync(marco), HttpStatusCode.NotFound);

            var anterior = (await dono.GetFromJsonAsync<MarcoPessoal>(marco))!;
            await Conferir(dono.PutAsJsonAsync(marco, new { titulo = "Revisado", dataMarco = data.AddDays(1), anterior.Versao }),
                HttpStatusCode.NoContent);
            await Conferir(dono.DeleteAsync(ComVersao(marco, anterior.Versao)), HttpStatusCode.Conflict);
            var atual = (await dono.GetFromJsonAsync<MarcoPessoal>(marco))!;
            await Conferir(dono.DeleteAsync(ComVersao(marco, atual.Versao)), HttpStatusCode.NoContent);
            Assert.Empty((await dono.GetFromJsonAsync<MarcoPessoal[]>(linha + "/marcos"))!);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.MarcosPessoais WHERE VidaId = {vida};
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
