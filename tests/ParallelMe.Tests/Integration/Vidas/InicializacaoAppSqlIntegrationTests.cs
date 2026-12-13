using System.Net;
using System.Net.Http.Json;
using apiParallelMe.Controllers;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class InicializacaoAppSqlIntegrationTests
{
    [Fact]
    public async Task ConsultasIniciaisRespeitamIdentidadeEParticipacao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var cliente = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var visitante = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var cadastro = await cliente.GetAsync("/api/app/cadastro");
        Assert.Equal(HttpStatusCode.OK, cadastro.StatusCode);
        Assert.True(cadastro.Headers.CacheControl?.NoStore);
        var configuracao = await cadastro.Content.ReadFromJsonAsync<InicializacaoAppController.ConfiguracaoCadastro>();
        Assert.InRange(configuracao!.IdadeMinima, 18, 120);
        Assert.True(configuracao.Senha.Maximo >= configuracao.Senha.Minimo);
        Assert.NotNull(await cliente.GetFromJsonAsync<StatusPublicoController.VisaoGeralStatus>("/api/status/visao-geral"));

        var titular = NovoUsuario();
        var outro = NovoUsuario();
        var vida = Guid.NewGuid();
        var inicio = $"/api/vidas/{vida}/inicio";
        using var contaAnonima = await cliente.GetAsync("/api/app/conta");
        using var vidaAnonima = await cliente.GetAsync(inicio);
        Assert.Equal(HttpStatusCode.Unauthorized, contaAnonima.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, vidaAnonima.StatusCode);

        try
        {
            db.AddRange(titular, outro);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(titular.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOutro = Sessao.Criar(outro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoOutro);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT vidas.Vidas (VidaId, Nome) VALUES ({vida}, N'Vida de teste de inicialização');
                INSERT vidas.Participantes (VidaId, UsuarioId, Papel) VALUES ({vida}, {titular.UsuarioId}, 1);
                """);

            Autenticar(cliente, sessao);
            Autenticar(visitante, sessaoOutro);
            var conta = await cliente.GetFromJsonAsync<InicializacaoAppController.ResumoContaApp>("/api/app/conta");
            var outraConta = await visitante.GetFromJsonAsync<InicializacaoAppController.ResumoContaApp>("/api/app/conta");
            Assert.Equal(titular.UsuarioId, conta!.Perfil.UsuarioId);
            Assert.Equal(outro.UsuarioId, outraConta!.Perfil.UsuarioId);
            using var proibida = await visitante.GetAsync(inicio);
            Assert.Equal(HttpStatusCode.NotFound, proibida.StatusCode);
            var detalhe = await cliente.GetFromJsonAsync<InicializacaoVidaController.ResumoInicialVida>(inicio);
            Assert.Equal(vida, detalhe!.Vida.VidaId);
            Assert.True(detalhe.Vida.SouProprietario);
            Assert.NotNull(detalhe.PrimeiraPaginaCategoriasHistorias);
            Assert.NotNull(detalhe.PrimeiraPaginaCategoriasMemorias);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }
}
