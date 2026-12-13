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

public sealed class RevisoesBifurcacaoSqlIntegrationTests
{
    [Fact]
    public async Task AutorRevisaEExcluiSimulacaoPreservandoVinculosDeMissoes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var outro = NovoUsuario();
        var vida = Guid.NewGuid();
        var bifurcacao = Guid.NewGuid();
        var alternativa = Guid.NewGuid();
        var missao = Guid.NewGuid();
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
                INSERT vidas.Bifurcacoes (BifurcacaoId, VidaId, UsuarioId, Titulo, Decisao)
                VALUES ({bifurcacao}, {vida}, {autor.UsuarioId}, N'Antes', N'Antes');
                INSERT vidas.AlternativasBifurcacao (AlternativaId, BifurcacaoId, UsuarioId, Titulo, Consequencia, Classificacao)
                VALUES ({alternativa}, {bifurcacao}, {autor.UsuarioId}, N'Opção inicial', N'Estudar efeitos', 3);
                INSERT usuarios.MissoesReais (MissaoId, UsuarioId, AlternativaOrigemId, Titulo, AcaoPlanejada)
                VALUES ({missao}, {autor.UsuarioId}, {alternativa}, N'Teste', N'Avaliar');
                """);

            var rota = $"/api/vidas/{vida}/bifurcacoes/{bifurcacao}";
            var opcao = rota + $"/alternativas/{alternativa}";
            var antes = (await dono.GetFromJsonAsync<BifurcacaoResponse>(rota))!;
            var proposta = (await dono.GetFromJsonAsync<AlternativaResponse>(opcao))!;
            await Conferir(editor.GetAsync(rota + "/historico"), HttpStatusCode.NotFound);
            await Conferir(editor.PutAsJsonAsync(rota, new { antes.VersaoRegistro, titulo = "Alheia", decisao = "Alheia" }),
                HttpStatusCode.NotFound);
            await Conferir(dono.PutAsJsonAsync(rota, new { antes.VersaoRegistro, titulo = "Depois", decisao = "Revisada" }),
                HttpStatusCode.NoContent);
            Assert.Equal("Antes", Assert.Single((await dono.GetFromJsonAsync<RevisaoBifurcacao[]>(rota + "/historico"))!).Titulo);
            await Conferir(dono.PutAsJsonAsync(opcao, new { proposta.VersaoRegistro, titulo = "Nova", consequencia = "Nova", classificacao = 4 }),
                HttpStatusCode.NoContent);
            Assert.Equal((byte)3, Assert.Single((await dono.GetFromJsonAsync<RevisaoAlternativa[]>(opcao + "/historico"))!).Classificacao);
            var atual = (await dono.GetFromJsonAsync<AlternativaResponse>(opcao))!;
            await Conferir(dono.DeleteAsync(ComVersao(opcao, proposta.VersaoRegistro)), HttpStatusCode.Conflict);
            await Conferir(dono.DeleteAsync(ComVersao(opcao, atual.VersaoRegistro)), HttpStatusCode.Conflict);
            var revisada = (await dono.GetFromJsonAsync<BifurcacaoResponse>(rota))!;
            await Conferir(dono.DeleteAsync(ComVersao(rota, revisada.VersaoRegistro)), HttpStatusCode.Conflict);
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE usuarios.MissoesReais WHERE MissaoId = {missao}");
            await Conferir(dono.DeleteAsync(ComVersao(opcao, atual.VersaoRegistro)), HttpStatusCode.NoContent);
            await Conferir(dono.DeleteAsync(ComVersao(rota, revisada.VersaoRegistro)), HttpStatusCode.NoContent);
            await Conferir(dono.GetAsync(rota + "/historico"), HttpStatusCode.NotFound);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE usuarios.MissoesReais WHERE MissaoId = {missao};
                DELETE vidas.AlternativasBifurcacao WHERE BifurcacaoId = {bifurcacao};
                DELETE vidas.Bifurcacoes WHERE BifurcacaoId = {bifurcacao};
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
