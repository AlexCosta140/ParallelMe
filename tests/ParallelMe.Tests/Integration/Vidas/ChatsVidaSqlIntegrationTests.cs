using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class ChatsVidaSqlIntegrationTests
{
    [Fact]
    public async Task ChatAplicaPrivacidadeIdempotenciaParticipacaoEExpurgo()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var convidado = NovoUsuario();
        var terceiro = NovoUsuario();
        var dono = autor.UsuarioId;
        var membro = convidado.UsuarioId;
        var outro = terceiro.UsuarioId;
        var vida = Guid.NewGuid();

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var admin = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var leitor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var extra = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(autor, convidado, terceiro);
            await db.SaveChangesAsync();
            var administrador = Sessao.Criar(dono, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoMembro = Sessao.Criar(membro, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOutro = Sessao.Criar(outro, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(administrador, sessaoMembro, sessaoOutro);
            await db.SaveChangesAsync();

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Teste de chats');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {dono}, 1), ({vida}, {membro}, 3), ({vida}, {outro}, 2);
                """);

            var rota = $"/api/vidas/{vida}/chats";
            await Conferir(admin.GetAsync(rota), HttpStatusCode.Unauthorized);
            Autenticar(admin, administrador);
            Autenticar(leitor, sessaoMembro);
            Autenticar(extra, sessaoOutro);

            var requisicao = new { idempotencia = Guid.NewGuid(), tipo = "GRUPO", titulo = "Grupo", destinatarios = new[] { membro } };
            var grupo = await Ler<ChatCriado>(admin.PostAsJsonAsync(rota, requisicao), HttpStatusCode.Created);
            Assert.Equal(grupo, await Ler<ChatCriado>(admin.PostAsJsonAsync(rota, requisicao), HttpStatusCode.Created));
            await Conferir(admin.PostAsJsonAsync(rota, new { requisicao.idempotencia, requisicao.tipo, titulo = "Outro", requisicao.destinatarios }),
                HttpStatusCode.Conflict);

            var chat = $"{rota}/{grupo.ChatId}";
            var mensagens = $"{chat}/mensagens";
            Assert.Empty((await extra.GetFromJsonAsync<ChatVida[]>(rota))!);
            Assert.Equal(grupo.ChatId, Assert.Single((await leitor.GetFromJsonAsync<ChatVida[]>(rota))!).ChatId);
            Assert.Equal(dono, (await leitor.GetFromJsonAsync<DetalheChatVida>(chat))!.Chat.AdministradorId);
            await Conferir(extra.GetAsync(chat), HttpStatusCode.NotFound);

            var texto = new { idempotencia = Guid.NewGuid(), texto = "Mensagem anterior" };
            var primeira = await Ler<MensagemChatVida>(leitor.PostAsJsonAsync(mensagens, texto), HttpStatusCode.OK);
            Assert.Equal(primeira, await Ler<MensagemChatVida>(leitor.PostAsJsonAsync(mensagens, texto), HttpStatusCode.OK));
            await Conferir(leitor.PostAsJsonAsync(mensagens, new { texto.idempotencia, texto = "Outro conteúdo" }), HttpStatusCode.Conflict);
            await Conferir(leitor.PutAsJsonAsync($"{chat}/membros/{outro}", new { incluir = true }), HttpStatusCode.Forbidden);
            await Conferir(admin.PutAsJsonAsync($"{chat}/membros/{Guid.NewGuid()}", new { incluir = true }), HttpStatusCode.BadRequest);
            await Conferir(admin.PutAsJsonAsync($"{chat}/membros/{outro}", new { incluir = true }), HttpStatusCode.NoContent);
            Assert.Empty((await extra.GetFromJsonAsync<MensagemChatVida[]>(mensagens))!);
            var segunda = await Ler<MensagemChatVida>(admin.PostAsJsonAsync(mensagens,
                new { idempotencia = Guid.NewGuid(), texto = "Mensagem nova" }), HttpStatusCode.OK);
            Assert.Equal(segunda, Assert.Single((await extra.GetFromJsonAsync<MensagemChatVida[]>(mensagens))!));
            Assert.Equal(primeira, Assert.Single((await leitor.GetFromJsonAsync<MensagemChatVida[]>($"{mensagens}?antesDe={segunda.MensagemId}"))!));

            await Conferir(admin.PutAsJsonAsync($"{chat}/membros/{outro}", new { incluir = false }), HttpStatusCode.NoContent);
            await Conferir(extra.GetAsync(mensagens), HttpStatusCode.NotFound);
            await Conferir(admin.PutAsJsonAsync($"{chat}/membros/{outro}", new { incluir = true }), HttpStatusCode.NoContent);
            Assert.Empty((await extra.GetFromJsonAsync<MensagemChatVida[]>(mensagens))!);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Participantes SET StatusParticipacao = 2, DataSaida = SYSUTCDATETIME()
                WHERE VidaId = {vida} AND UsuarioId = {outro};
                """);
            await Conferir(extra.GetAsync(chat), HttpStatusCode.NotFound);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Participantes SET StatusParticipacao = 1, DataSaida = NULL, DataEntrada = DATEADD(day, 1, DataEntrada)
                WHERE VidaId = {vida} AND UsuarioId = {outro};
                """);
            await Conferir(extra.GetAsync(chat), HttpStatusCode.NotFound);

            var direto = await Ler<ChatCriado>(admin.PostAsJsonAsync(rota,
                new { idempotencia = Guid.NewGuid(), tipo = "DIRETO", destinatarios = new[] { membro } }), HttpStatusCode.Created);
            var chatDireto = $"{rota}/{direto.ChatId}";
            await Conferir(admin.PutAsJsonAsync($"{chatDireto}/membros/{outro}", new { incluir = true }), HttpStatusCode.Forbidden);
            await Conferir(leitor.DeleteAsync($"{chatDireto}/membros/eu"), HttpStatusCode.NoContent);
            await Conferir(admin.PostAsJsonAsync($"{chatDireto}/mensagens", new { idempotencia = Guid.NewGuid(), texto = "Chat encerrado" }),
                HttpStatusCode.Conflict);
            await Conferir(admin.DeleteAsync($"{chat}/membros/eu"), HttpStatusCode.NoContent);
            Assert.Equal(membro, (await leitor.GetFromJsonAsync<DetalheChatVida>(chat))!.Chat.AdministradorId);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE vidas.Vidas SET StatusVida = 4, SolicitacaoExclusaoEm = DATEADD(day, -2, SYSUTCDATETIME()),
                    ExclusaoDefinitivaPrevistaEm = DATEADD(day, -1, SYSUTCDATETIME()), ExclusaoSolicitadaPorUsuarioId = {dono}
                WHERE VidaId = {vida};
                """);
            Assert.False(await db.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM vidas.ChatsVida WHERE VidaId = {vida}").AnyAsync());
            Assert.False(await db.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM vidas.MensagensChatVida WHERE ChatId = {grupo.ChatId}").AnyAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.ChatsVida WHERE VidaId = {vida};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({dono}, {membro}, {outro});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({dono}, {membro}, {outro});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({dono}, {membro}, {outro});
                """);
        }
    }

    private sealed record ChatCriado(Guid ChatId);

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<T> Ler<T>(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
        return Assert.IsType<T>(await resposta.Content.ReadFromJsonAsync<T>());
    }
}
