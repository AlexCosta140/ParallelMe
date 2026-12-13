using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class GestaoCompartilhamentosSqlIntegrationTests
{
    [Theory]
    [InlineData("continuos", 1, "Título atual", 2)]
    [InlineData("copias", 2, "Primeiro título", 1)]
    public async Task AutorGerenciaPublicoERecebedorOrganizaSuaCaixa(string caminho, byte modo, string titulo, int mensagens)
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var primeiro = NovoUsuario();
        var segundo = NovoUsuario();
        var vida = Guid.NewGuid();
        var conversa = Guid.Empty;
        var compartilhamento = Guid.Empty;

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var remetente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var recebedor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var outro = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(autor, primeiro, segundo);
            await db.SaveChangesAsync();
            var sessaoAutor = Sessao.Criar(autor.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoPrimeiro = Sessao.Criar(primeiro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoSegundo = Sessao.Criar(segundo.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoAutor, sessaoPrimeiro, sessaoSegundo);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida de teste');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel)
                VALUES ({vida}, {autor.UsuarioId}, 1), ({vida}, {primeiro.UsuarioId}, 3), ({vida}, {segundo.UsuarioId}, 2);
                """);
            db.ChangeTracker.Clear();
            var conversas = new ConversasVida(db);
            conversa = (await conversas.CriarAsync(autor.UsuarioId, vida, "Primeiro título", default)).Id;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, 1, 2, N'Antes da cópia');
                """);
            compartilhamento = (await conversas.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = modo, Destinatarios = [primeiro.UsuarioId] }, default)).Id;
            await conversas.EditarAsync(autor.UsuarioId, vida, conversa, "Título atual", null, default);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, 2, 3, N'Depois da cópia');
                """);

            var prefixo = $"/api/vidas/{vida}/conversas";
            var caixa = $"{prefixo}/compartilhamentos/{caminho}";
            var enviado = $"{caixa}/enviados/{compartilhamento}";
            var recebido = $"{caixa}/recebidos/{compartilhamento}";
            var rotaMensagens = $"{prefixo}/{conversa}/mensagens?compartilhamentoId={compartilhamento}";
            await Conferir(remetente.GetAsync(enviado), HttpStatusCode.Unauthorized);
            Autenticar(remetente, sessaoAutor);
            Autenticar(recebedor, sessaoPrimeiro);
            Autenticar(outro, sessaoSegundo);

            Assert.Equal(compartilhamento, Assert.Single((await remetente.GetFromJsonAsync<CompartilhamentoEnviado[]>($"{caixa}/enviados"))!).CompartilhamentoId);
            Assert.Equal(compartilhamento, Assert.Single((await remetente.GetFromJsonAsync<CompartilhamentoEnviado[]>($"{caixa}/conversas/{conversa}/enviados"))!).CompartilhamentoId);
            Assert.Equal(new ResumoEnviados(1, 0), await remetente.GetFromJsonAsync<ResumoEnviados>($"{caixa}/enviados/resumo"));
            var antes = (await remetente.GetFromJsonAsync<CompartilhamentoEnviado>(enviado))!;
            Assert.Equal(titulo, antes.Titulo);
            Assert.Equal(primeiro.UsuarioId, Assert.Single((await remetente.GetFromJsonAsync<DestinatarioCompartilhamento[]>($"{enviado}/destinatarios"))!).UsuarioId);
            Assert.Equal(2, (await remetente.GetFromJsonAsync<CandidatoCompartilhamento[]>($"{enviado}/candidatos"))!.Length);
            await Conferir(recebedor.GetAsync($"{enviado}/destinatarios"), HttpStatusCode.NotFound);
            await Conferir(outro.GetAsync(recebido), HttpStatusCode.NotFound);
            Assert.Equal(mensagens, (await recebedor.GetFromJsonAsync<MensagemConversa[]>(rotaMensagens))!.Length);
            Assert.Equal(compartilhamento, Assert.Single((await recebedor.GetFromJsonAsync<CompartilhamentoRecebido[]>($"{caixa}/recebidos"))!).CompartilhamentoId);
            Assert.Equal(new ResumoRecebidos(1, 0), await recebedor.GetFromJsonAsync<ResumoRecebidos>($"{caixa}/recebidos/resumo"));

            var exportacao = $"{prefixo}/{conversa}/exportacao?compartilhamentoId={compartilhamento}";
            var texto = await recebedor.GetStringAsync(exportacao);
            Assert.Contains("Antes da cópia", texto);
            Assert.Equal(modo == 1, texto.Contains("Depois da cópia", StringComparison.Ordinal));
            var markdown = await recebedor.GetStringAsync($"{exportacao}&formato=md&de=1&ate=1");
            Assert.Contains("    Antes da cópia", markdown);
            Assert.DoesNotContain("Depois da cópia", markdown);
            using var respostaPdf = await recebedor.GetAsync($"{exportacao}&formato=pdf");
            Assert.Equal(HttpStatusCode.OK, respostaPdf.StatusCode);
            Assert.Equal("application/pdf", respostaPdf.Content.Headers.ContentType!.MediaType);
            using var bytesPdf = new MemoryStream(await respostaPdf.Content.ReadAsByteArrayAsync());
            using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(bytesPdf, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            Assert.Equal(1, pdf.PageCount);
            await Conferir(outro.GetAsync(exportacao), HttpStatusCode.NotFound);

            await Conferir(recebedor.PutAsync($"{recebido}/arquivo", null), HttpStatusCode.NoContent);
            await Conferir(recebedor.PutAsync($"{recebido}/arquivo", null), HttpStatusCode.NoContent);
            Assert.NotNull((await recebedor.GetFromJsonAsync<CompartilhamentoRecebido>(recebido))!.ArquivadoEm);
            Assert.Empty((await recebedor.GetFromJsonAsync<CompartilhamentoRecebido[]>($"{caixa}/recebidos"))!);
            Assert.Single((await recebedor.GetFromJsonAsync<CompartilhamentoRecebido[]>($"{caixa}/recebidos?arquivados=true"))!);
            Assert.Equal(new ResumoRecebidos(0, 1), await recebedor.GetFromJsonAsync<ResumoRecebidos>($"{caixa}/recebidos/resumo"));

            await Conferir(recebedor.PutAsJsonAsync($"{enviado}/publico", new { antes.VersaoPublico, escopo = 1, destinatarios = Array.Empty<Guid>() }), HttpStatusCode.NotFound);
            var adicionado = await Alterar(remetente.PutAsJsonAsync($"{enviado}/destinatarios/{segundo.UsuarioId}", new { antes.VersaoPublico }));
            Assert.Equal(titulo, (await outro.GetFromJsonAsync<CompartilhamentoRecebido>(recebido))!.Titulo);
            Assert.Null((await outro.GetFromJsonAsync<CompartilhamentoRecebido>(recebido))!.ArquivadoEm);
            await Conferir(recebedor.DeleteAsync($"{recebido}/arquivo"), HttpStatusCode.NoContent);

            var remocao = $"{enviado}/destinatarios/{primeiro.UsuarioId}/remocao";
            await Conferir(remetente.PostAsJsonAsync(remocao, new { antes.VersaoPublico }), HttpStatusCode.Conflict);
            var reduzido = await Alterar(remetente.PostAsJsonAsync(remocao, new { adicionado.VersaoPublico }));
            await Conferir(recebedor.GetAsync(recebido), HttpStatusCode.NotFound);
            await Conferir(recebedor.GetAsync(rotaMensagens), HttpStatusCode.NotFound);
            await Conferir(recebedor.GetAsync(exportacao), HttpStatusCode.NotFound);
            Assert.NotNull(Assert.Single((await remetente.GetFromJsonAsync<DestinatarioCompartilhamento[]>($"{enviado}/destinatarios?incluirRemovidos=true"))!,
                d => d.UsuarioId == primeiro.UsuarioId).RemovidoEm);

            await Conferir(remetente.PostAsJsonAsync($"{enviado}/destinatarios/{segundo.UsuarioId}/remocao",
                new { reduzido.VersaoPublico }), HttpStatusCode.Conflict);
            await Conferir(remetente.PutAsJsonAsync($"{enviado}/publico", new { reduzido.VersaoPublico, escopo = 2, destinatarios = new[] { Guid.NewGuid() } }),
                HttpStatusCode.BadRequest);
            var todos = await Alterar(remetente.PutAsJsonAsync($"{enviado}/publico",
                new { reduzido.VersaoPublico, escopo = 1, destinatarios = Array.Empty<Guid>() }));
            Assert.Equal(1, todos.Escopo);
            Assert.Equal(mensagens, (await recebedor.GetFromJsonAsync<MensagemConversa[]>(rotaMensagens))!.Length);
            var eventos = (await remetente.GetFromJsonAsync<EventoPublicoCompartilhamento[]>($"{enviado}/historico"))!;
            Assert.Equal(3, eventos.Length);
            Assert.Equal(segundo.UsuarioId, Assert.Single(eventos[0].Removidos));
            Assert.Equal(primeiro.UsuarioId, Assert.Single(eventos[1].Removidos));
            Assert.Equal(segundo.UsuarioId, Assert.Single(eventos[2].Incluidos));

            await Conferir(outro.PutAsync($"{recebido}/arquivo", null), HttpStatusCode.NoContent);
            await Conferir(remetente.DeleteAsync($"{prefixo}/{conversa}/compartilhamentos/{compartilhamento}"), HttpStatusCode.NoContent);
            await Conferir(outro.GetAsync(recebido), HttpStatusCode.NotFound);
            Assert.Equal(new ResumoRecebidos(0, 0), await outro.GetFromJsonAsync<ResumoRecebidos>($"{caixa}/recebidos/resumo"));
            Assert.Equal(new ResumoEnviados(0, 1), await remetente.GetFromJsonAsync<ResumoEnviados>($"{caixa}/enviados/resumo"));
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE ia.ConversaCompartilhamentoDestinatarios WHERE CompartilhamentoId = {compartilhamento};
                DELETE ia.ConversaCompartilhamentoMensagens WHERE CompartilhamentoId = {compartilhamento};
                DELETE ia.ConversaCompartilhamentos WHERE CompartilhamentoId = {compartilhamento};
                DELETE ia.Mensagens WHERE ConversaId = {conversa};
                DELETE ia.Conversas WHERE ConversaId = {conversa};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({autor.UsuarioId}, {primeiro.UsuarioId}, {segundo.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({autor.UsuarioId}, {primeiro.UsuarioId}, {segundo.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({autor.UsuarioId}, {primeiro.UsuarioId}, {segundo.UsuarioId});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<CompartilhamentoEnviado> Alterar(Task<HttpResponseMessage> chamada)
    {
        using var resposta = await chamada;
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<CompartilhamentoEnviado>())!;
    }
}
