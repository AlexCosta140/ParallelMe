using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class AdicionaisContratadosSqlIntegrationTests
{
    [Fact]
    public async Task ListaEDetalhaContratosSomenteParaTitular()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var outro = NovoUsuario();
        var assinatura = Guid.NewGuid();
        var adicional = Guid.NewGuid();
        var codigo = Guid.NewGuid().ToString("N");

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var terceiro = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        try
        {
            db.AddRange(autor, outro);
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(autor.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoOutro = Sessao.Criar(outro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoOutro);
            await db.SaveChangesAsync();
            Autenticar(titular, sessao);
            Autenticar(terceiro, sessaoOutro);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT assinaturas.Assinaturas (AssinaturaId, UsuarioId, PlanoId, StatusAssinatura, DataContratacao)
                SELECT {assinatura}, {autor.UsuarioId}, PlanoId, 'PENDENTE', SYSUTCDATETIME()
                FROM assinaturas.Planos WHERE CodigoPlano = 'B';
                INSERT assinaturas.AssinaturasVidasAdicionais (AssinaturaVidaAdicionalId, AssinaturaId, ValorMensal)
                VALUES ({adicional}, {assinatura}, 10.00);
                INSERT armazenamento.PacotesEspaco (Codigo, Nome, EspacoBytes, ValorMensal)
                VALUES ({codigo}, N'Pacote teste', 10000, 9.00);
                INSERT armazenamento.AssinaturasEspaco (UsuarioId, PacoteEspacoId, StatusAssinatura, DataInicio)
                SELECT {autor.UsuarioId}, PacoteEspacoId, 'ATIVA', SYSUTCDATETIME()
                FROM armazenamento.PacotesEspaco WHERE Codigo = {codigo};
                """);

            const string vidas = "/api/comercial/vidas-adicionais/contratos";
            const string armazenamento = "/api/comercial/armazenamento/contratos";
            var vaga = Assert.Single((await titular.GetFromJsonAsync<VidaAdicionalContratada[]>(vidas + "?status=PENDENTE"))!);
            Assert.Equal(assinatura, vaga.AssinaturaId);
            Assert.Equal(10m, (await titular.GetFromJsonAsync<VidaAdicionalContratada>($"{vidas}/{adicional}"))!.ValorMensal);
            Assert.Empty((await terceiro.GetFromJsonAsync<VidaAdicionalContratada[]>(vidas))!);
            using var restrita = await terceiro.GetAsync($"{vidas}/{adicional}");
            Assert.Equal(HttpStatusCode.NotFound, restrita.StatusCode);

            var espaco = Assert.Single((await titular.GetFromJsonAsync<EspacoAdicionalContratado[]>(armazenamento + "?status=ATIVA"))!);
            Assert.Equal(10000, espaco.BytesPacote);
            Assert.Equal("Pacote teste", (await titular.GetFromJsonAsync<EspacoAdicionalContratado>($"{armazenamento}/{espaco.Id}"))!.NomePacote);
            Assert.Empty((await terceiro.GetFromJsonAsync<EspacoAdicionalContratado[]>(armazenamento))!);
            using var espacoRestrito = await terceiro.GetAsync($"{armazenamento}/{espaco.Id}");
            Assert.Equal(HttpStatusCode.NotFound, espacoRestrito.StatusCode);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE armazenamento.AssinaturasEspaco WHERE UsuarioId = {autor.UsuarioId};
                DELETE armazenamento.PacotesEspaco WHERE Codigo = {codigo};
                DELETE assinaturas.AssinaturasVidasAdicionais WHERE AssinaturaVidaAdicionalId = {adicional};
                DELETE assinaturas.Assinaturas WHERE AssinaturaId = {assinatura};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }
}
