using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Notificacoes;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Notificacoes;

public sealed class PreferenciasCanaisSqlIntegrationTests
{
    [Theory]
    [InlineData("app", true)]
    [InlineData("push", true)]
    [InlineData("email", false)]
    public async Task PreferenciasIsolamContaECanalComHistorico(string canal, bool habilitadaPorPadrao)
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var conta = NovoUsuario();
        var outra = NovoUsuario();
        var aviso = Guid.NewGuid();
        var codigoTeste = $"TESTE_{Guid.NewGuid():N}";
        var obrigatorio = $"{codigoTeste}_OBRIG";
        var email = canal == "email";
        var categoria = email ? "ARMAZENAMENTO" : codigoTeste;
        var tipo = email ? "ARMAZENAMENTO_70" : codigoTeste;
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var terceiro = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(conta, outra);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(conta.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOutra = Sessao.Criar(outra.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoOutra);
            await db.SaveChangesAsync();

            if (!email)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT notificacoes.Categorias (Codigo, Nome) VALUES ({categoria}, N'Categoria de teste');
                    INSERT notificacoes.Tipos (CategoriaNotificacaoId, Codigo, Nome, Obrigatoria)
                    SELECT g.CategoriaNotificacaoId, x.Codigo, N'Tipo de teste', x.Obrigatoria
                    FROM notificacoes.Categorias g CROSS JOIN (VALUES ({tipo}, 0), ({obrigatorio}, 1)) x(Codigo, Obrigatoria)
                    WHERE g.Codigo = {categoria};
                    INSERT notificacoes.ConfiguracoesEventos (TipoNotificacaoId, CanalNotificacaoId)
                    SELECT t.TipoNotificacaoId, c.CanalNotificacaoId FROM notificacoes.Tipos t
                    CROSS JOIN notificacoes.Canais c WHERE t.Codigo IN ({tipo}, {obrigatorio}) AND c.Codigo IN ('APP','PUSH');
                    """);

            if (canal == "app")
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT notificacoes.Notificacoes (NotificacaoId, UsuarioId, TipoNotificacaoId, Titulo, Mensagem, Prioridade)
                    SELECT {aviso}, {conta.UsuarioId}, t.TipoNotificacaoId, N'Teste', N'Mensagem', 'NORMAL'
                    FROM notificacoes.Tipos t WHERE t.Codigo = {tipo};
                    """);

            var raiz = $"/api/notificacoes/preferencias/{canal}";
            var rotaTipo = $"{raiz}/tipos/{tipo}";
            var rotaCategoria = $"{raiz}/categorias/{categoria}";
            await Conferir(cliente.GetAsync(rotaTipo), HttpStatusCode.Unauthorized);
            Autenticar(cliente, sessao);
            Autenticar(terceiro, sessaoOutra);
            var inicial = (await cliente.GetFromJsonAsync<PreferenciaCanal>(rotaTipo))!;
            Assert.Null(inicial.Preferencia);
            Assert.Equal(habilitadaPorPadrao, inicial.Efetiva);
            Assert.Contains((await cliente.GetFromJsonAsync<PreferenciaCanal[]>($"{raiz}/tipos?categoria={categoria}"))!,
                p => p.Tipo == tipo);
            Assert.Contains((await cliente.GetFromJsonAsync<CategoriaCanal[]>($"{raiz}/categorias"))!, c => c.Codigo == categoria);
            Assert.True((await cliente.GetFromJsonAsync<CategoriaCanal>(rotaCategoria))!.Tipos > 0);
            Assert.Equal(0, (await cliente.GetFromJsonAsync<ResumoCanal>($"{raiz}/resumo"))!.Personalizadas);
            if (!email)
                await Conferir(cliente.PutAsJsonAsync($"{raiz}/tipos/{obrigatorio}", new { habilitada = false }), HttpStatusCode.Conflict);

            var dados = new { habilitada = !habilitadaPorPadrao };
            await Conferir(cliente.PutAsJsonAsync(rotaTipo, dados), HttpStatusCode.OK);
            var personalizada = (await cliente.GetFromJsonAsync<PreferenciaCanal>(rotaTipo))!;
            Assert.Equal(!habilitadaPorPadrao, personalizada.Efetiva);
            Assert.Null((await terceiro.GetFromJsonAsync<PreferenciaCanal>(rotaTipo))!.Preferencia);

            if (canal == "app")
            {
                await Conferir(cliente.GetAsync($"/api/notificacoes/{aviso}"), HttpStatusCode.NotFound);
                Assert.True((await cliente.GetFromJsonAsync<PreferenciaCanal>($"/api/notificacoes/preferencias/push/tipos/{tipo}"))!.Efetiva);
            }

            await Conferir(cliente.PutAsJsonAsync(rotaTipo, dados), HttpStatusCode.OK);
            Assert.Single((await cliente.GetFromJsonAsync<EventoPreferenciaCanal[]>($"{raiz}/historico?tipo={tipo}"))!);
            await Conferir(cliente.DeleteAsync(rotaTipo), HttpStatusCode.OK);
            Assert.Equal(habilitadaPorPadrao, (await cliente.GetFromJsonAsync<PreferenciaCanal>(rotaTipo))!.Efetiva);
            if (canal == "app")
                await Conferir(cliente.GetAsync($"/api/notificacoes/{aviso}"), HttpStatusCode.OK);

            await Conferir(cliente.PutAsJsonAsync(rotaCategoria, dados), HttpStatusCode.OK);
            Assert.Equal(!habilitadaPorPadrao, (await cliente.GetFromJsonAsync<PreferenciaCanal>(rotaTipo))!.Efetiva);
            if (!email)
                Assert.True((await cliente.GetFromJsonAsync<PreferenciaCanal>($"{raiz}/tipos/{obrigatorio}"))!.Efetiva);
            await Conferir(cliente.DeleteAsync(rotaCategoria), HttpStatusCode.OK);
            Assert.Null((await cliente.GetFromJsonAsync<PreferenciaCanal>(rotaTipo))!.Preferencia);
            var historico = (await cliente.GetFromJsonAsync<EventoPreferenciaCanal[]>($"{raiz}/historico?tipo={tipo}"))!;
            Assert.Equal(4, historico.Length);
            Assert.Null(historico[0].Atual);
            Assert.Empty((await terceiro.GetFromJsonAsync<EventoPreferenciaCanal[]>($"{raiz}/historico"))!);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE notificacoes.Notificacoes WHERE NotificacaoId = {aviso};
                DELETE notificacoes.PreferenciasUsuario WHERE UsuarioId IN ({conta.UsuarioId}, {outra.UsuarioId});
                DELETE e FROM notificacoes.ConfiguracoesEventos e JOIN notificacoes.Tipos t ON t.TipoNotificacaoId = e.TipoNotificacaoId
                    WHERE t.Codigo IN ({codigoTeste}, {obrigatorio});
                DELETE notificacoes.Tipos WHERE Codigo IN ({codigoTeste}, {obrigatorio});
                DELETE notificacoes.Categorias WHERE Codigo = {codigoTeste};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({conta.UsuarioId}, {outra.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({conta.UsuarioId}, {outra.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({conta.UsuarioId}, {outra.UsuarioId});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }
}
