using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class EtapasMissaoSqlIntegrationTests
{
    [Fact]
    public async Task TitularGerenciaEtapasEConsultaProgresso()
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
        var id = Guid.NewGuid();
        var raiz = $"/api/missoes/{missao}";
        var etapas = raiz + "/etapas";
        var etapa = etapas + "/" + id;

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

            await Conferir(visitante.GetAsync(etapas), HttpStatusCode.NotFound);
            await Conferir(visitante.GetAsync(raiz + "/progresso"), HttpStatusCode.NotFound);
            var criacao = new { etapaId = id, titulo = "Primeira etapa", ordem = 2, prazo = new DateOnly(2000, 1, 1) };
            await Conferir(cliente.PostAsJsonAsync(etapas, criacao), HttpStatusCode.Created);
            await Conferir(cliente.PostAsJsonAsync(etapas, criacao), HttpStatusCode.Created);
            await Conferir(visitante.GetAsync(etapa), HttpStatusCode.NotFound);
            var original = Assert.Single((await cliente.GetFromJsonAsync<EtapaMissao[]>(etapas))!);
            Assert.Equal(1, (await cliente.GetFromJsonAsync<ProgressoMissao>(raiz + "/progresso"))!.Vencidas);
            await Conferir(cliente.PutAsJsonAsync(etapa, new { original.VersaoRegistro, titulo = "Etapa revisada", ordem = 0 }),
                HttpStatusCode.NoContent);
            await Conferir(cliente.PutAsJsonAsync(etapa + "/conclusao", new { original.VersaoRegistro, concluida = true }),
                HttpStatusCode.Conflict);
            var atual = (await cliente.GetFromJsonAsync<EtapaMissao>(etapa))!;
            Assert.Equal("Etapa revisada", atual.Titulo);
            await Conferir(cliente.PutAsJsonAsync(etapa + "/conclusao", new { atual.VersaoRegistro, concluida = true }),
                HttpStatusCode.NoContent);
            Assert.Empty((await cliente.GetFromJsonAsync<EtapaMissao[]>(etapas + "?concluida=false"))!);
            var progresso = (await cliente.GetFromJsonAsync<ProgressoMissao>(raiz + "/progresso"))!;
            Assert.Equal(new(1, 1, 0), progresso);
            var concluida = (await cliente.GetFromJsonAsync<EtapaMissao>(etapa))!;
            await Conferir(cliente.DeleteAsync(etapa + "?versao=" + Versao(concluida.VersaoRegistro)), HttpStatusCode.NoContent);

            var antes = (await cliente.GetFromJsonAsync<MissaoResponse>(raiz))!;
            await Conferir(cliente.PutAsJsonAsync(raiz, new { antes.VersaoRegistro, titulo = "Revisada", acaoPlanejada = "Comparar" }),
                HttpStatusCode.NoContent);
            Assert.Equal(1, (await cliente.GetFromJsonAsync<ResumoMissoes>("/api/missoes/resumo"))!.Pendentes);
            await Conferir(cliente.DeleteAsync(raiz + "?versao=" + Versao(antes.VersaoRegistro)), HttpStatusCode.Conflict);
            var revisada = (await cliente.GetFromJsonAsync<MissaoResponse>(raiz))!;
            await Conferir(cliente.PostAsJsonAsync(etapas, criacao), HttpStatusCode.Created);
            await Conferir(cliente.DeleteAsync(raiz + "?versao=" + Versao(revisada.VersaoRegistro)), HttpStatusCode.NoContent);
            await Conferir(cliente.GetAsync(etapa), HttpStatusCode.NotFound);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE usuarios.MissoesReais WHERE MissaoId = {missao};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({titular.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }

    private static string Versao(byte[] versao) => Uri.EscapeDataString(Convert.ToBase64String(versao));

    private static async Task Conferir(Task<HttpResponseMessage> tarefa, HttpStatusCode status)
    {
        using var resposta = await tarefa;
        Assert.True(resposta.StatusCode == status,
            $"Esperado {status}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }
}
