using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class ComentariosConteudoSqlIntegrationTests
{
    [Theory]
    [InlineData("historias", "historiaId")]
    [InlineData("memorias", "memoriaId")]
    public async Task ComentariosRespeitamPrivacidadePapeisEVersao(string tipo, string propriedadeId)
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var dono = NovoUsuario();
        var participante = NovoUsuario();
        var vida = Guid.NewGuid();
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var proprietario = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var convidado = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(dono, participante);
            await db.SaveChangesAsync();
            var sessaoDono = Sessao.Criar(dono.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoConvidado = Sessao.Criar(participante.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoDono, sessaoConvidado);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida para comentários');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {dono.UsuarioId}, 1), ({vida}, {participante.UsuarioId}, 3);
                """);
            Autenticar(proprietario, sessaoDono);
            Autenticar(convidado, sessaoConvidado);

            var recurso = $"/api/vidas/{vida}/{tipo}";
            var privado = await CriarConteudoAsync(proprietario, recurso, propriedadeId, true);
            await Conferir(proprietario.GetAsync($"{recurso}/{privado}/comentarios"), HttpStatusCode.NotFound);
            var conteudo = await CriarConteudoAsync(proprietario, recurso, propriedadeId, false);
            var rota = $"{recurso}/{conteudo}/comentarios";
            var dados = new { idempotencia = Guid.NewGuid(), texto = "Comentário principal" };
            Assert.False((await convidado.GetFromJsonAsync<ResumoComentarios>($"{rota}/resumo"))!.PodeComentar);
            await Conferir(convidado.PostAsJsonAsync(rota, dados), HttpStatusCode.Forbidden);

            string detalhe;
            using (var resposta = await proprietario.PostAsJsonAsync(rota, dados))
            {
                Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
                detalhe = resposta.Headers.Location!.PathAndQuery;
                Assert.StartsWith($"{rota}/", detalhe);
            }

            var criado = (await proprietario.GetFromJsonAsync<ComentarioConteudo>(detalhe))!;
            var repetido = await Ler<ComentarioConteudo>(proprietario.PostAsJsonAsync(rota, dados), HttpStatusCode.Created);
            Assert.Equal(criado.ComentarioId, repetido.ComentarioId);
            Assert.Single((await convidado.GetFromJsonAsync<ComentarioConteudo[]>(rota))!);

            var editado = await Ler<ComentarioConteudo>(proprietario.PutAsJsonAsync(detalhe,
                new { criado.VersaoRegistro, texto = "Comentário revisado" }));
            Assert.Equal("Comentário revisado", editado.Texto);
            await Conferir(proprietario.PutAsJsonAsync(detalhe, new { criado.VersaoRegistro, texto = "Versão antiga" }), HttpStatusCode.Conflict);
            var fixado = await Ler<ComentarioConteudo>(proprietario.PutAsJsonAsync($"{detalhe}/fixacao", new { editado.VersaoRegistro }));
            Assert.True(fixado.Fixado);
            var desfixado = await Ler<ComentarioConteudo>(proprietario.PostAsJsonAsync($"{detalhe}/desfixacao", new { fixado.VersaoRegistro }));
            Assert.False(desfixado.Fixado);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Participantes SET Papel = 2 WHERE VidaId = {vida} AND UsuarioId = {participante.UsuarioId};
                """);
            var respostaDados = new { idempotencia = Guid.NewGuid(), texto = "Uma resposta do editor" };
            var replica = await Ler<ComentarioConteudo>(convidado.PostAsJsonAsync($"{detalhe}/respostas", respostaDados), HttpStatusCode.Created);
            Assert.Equal(criado.ComentarioId, replica.PaiId);
            Assert.Equal(replica.ComentarioId, Assert.Single((await convidado.GetFromJsonAsync<ComentarioConteudo[]>($"{rota}/meus"))!).ComentarioId);
            Assert.Equal(replica.ComentarioId, Assert.Single((await proprietario.GetFromJsonAsync<ComentarioConteudo[]>($"{detalhe}/respostas"))!).ComentarioId);
            await Conferir(convidado.PostAsJsonAsync($"{detalhe}/ocultacao", new { desfixado.VersaoRegistro, motivo = "Teste" }), HttpStatusCode.Forbidden);

            var oculto = await Ler<ComentarioConteudo>(proprietario.PostAsJsonAsync($"{detalhe}/ocultacao", new { desfixado.VersaoRegistro, motivo = "Revisão" }));
            await Conferir(convidado.GetAsync(detalhe), HttpStatusCode.NotFound);
            await Conferir(convidado.GetAsync($"{rota}/{replica.ComentarioId}"), HttpStatusCode.NotFound);
            await Conferir(convidado.GetAsync($"{rota}/ocultos"), HttpStatusCode.Forbidden);
            Assert.Equal(oculto.ComentarioId, Assert.Single((await proprietario.GetFromJsonAsync<ComentarioConteudo[]>($"{rota}/ocultos"))!).ComentarioId);
            var restaurado = await Ler<ComentarioConteudo>(proprietario.PostAsJsonAsync($"{detalhe}/restauracao", new { oculto.VersaoRegistro }));
            Assert.False(restaurado.Oculto);
            var historico = (await proprietario.GetFromJsonAsync<EventoModeracaoComentario[]>($"{detalhe}/moderacao/historico"))!;
            Assert.Equal(new[] { "RESTAURADO", "OCULTO", "DESFIXADO", "FIXADO" }, historico.Select(e => e.Acao));
            Assert.Equal(1, (await convidado.GetFromJsonAsync<ResumoComentarios>($"{rota}/resumo"))!.Respostas);

            await Conferir(proprietario.PostAsJsonAsync($"{detalhe}/exclusao", new { restaurado.VersaoRegistro }), HttpStatusCode.NoContent);
            await Conferir(convidado.GetAsync($"{detalhe}/respostas"), HttpStatusCode.NotFound);
            Assert.True(await db.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM vidas.ComentariosConteudo WHERE ComentarioId = {criado.ComentarioId} AND Texto IS NULL").AnyAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.HistoriasHistorico WHERE HistoriaId IN (SELECT HistoriaId FROM vidas.Historias WHERE VidaId = {vida});
                DELETE memorias.MemoriaHistorico WHERE MemoriaId IN (SELECT MemoriaId FROM memorias.Memorias WHERE VidaId = {vida});
                DELETE vidas.Historias WHERE VidaId = {vida};
                DELETE memorias.Memorias WHERE VidaId = {vida};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({dono.UsuarioId}, {participante.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({dono.UsuarioId}, {participante.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({dono.UsuarioId}, {participante.UsuarioId});
                """);
        }
    }

    private static async Task<Guid> CriarConteudoAsync(HttpClient cliente, string rota, string propriedadeId, bool privada)
    {
        using var documento = await Ler<JsonDocument>(
            cliente.PostAsJsonAsync(rota, new { titulo = "Registro", conteudo = "Conteúdo compartilhável", classificacao = 1, privada }),
            HttpStatusCode.Created);
        return documento.RootElement.GetProperty(propriedadeId).GetGuid();
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<T> Ler<T>(Task<HttpResponseMessage> chamada, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
        return Assert.IsType<T>(await resposta.Content.ReadFromJsonAsync<T>());
    }
}
