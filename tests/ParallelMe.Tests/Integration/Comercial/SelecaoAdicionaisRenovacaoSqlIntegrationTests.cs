using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Comercial;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Comercial;

[Collection("Comercial SQL exclusivo")]
public sealed class SelecaoAdicionaisRenovacaoSqlIntegrationTests
{
    [Fact]
    public async Task SelecionaCotaERevogaComControleDeVersao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var outro = NovoUsuario();
        var assinatura = Guid.NewGuid();
        var codigo = Guid.NewGuid().ToString("N");

        using var fabrica = new FabricaApi(conexao, opcoes);
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var terceiro = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "B");
        var temPreco = await db.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM assinaturas.PrecosVagasWeb WHERE PlanoId = {plano.PlanoId}").AnyAsync();
        var precoAnterior = await db.Database.SqlQuery<PrecoVagasWeb>($"""
            SELECT PlanoId, ValorMensal, Habilitado, VersaoRegistro FROM assinaturas.PrecosVagasWeb WHERE PlanoId = {plano.PlanoId}
            """).SingleOrDefaultAsync();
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
                UPDATE assinaturas.Planos SET ValorMensal = 20, Ativo = 1, DisponivelParaVenda = 1 WHERE PlanoId = {plano.PlanoId};
                INSERT assinaturas.Assinaturas (AssinaturaId, UsuarioId, PlanoId, StatusAssinatura, ProvedorPagamento,
                    RenovacaoAutomatica, DataContratacao, DataInicioVigencia, DataFimPeriodoAtual)
                VALUES ({assinatura}, {autor.UsuarioId}, {plano.PlanoId}, 'ATIVA', 'MERCADO_PAGO', 0,
                    DATEADD(day,-1,SYSUTCDATETIME()), DATEADD(day,-1,SYSUTCDATETIME()), DATEADD(day,29,SYSUTCDATETIME()));
                UPDATE assinaturas.PrecosVagasWeb SET ValorMensal = 8, Habilitado = 1 WHERE PlanoId = {plano.PlanoId};
                IF @@ROWCOUNT = 0 INSERT assinaturas.PrecosVagasWeb (PlanoId, ValorMensal, Habilitado)
                VALUES ({plano.PlanoId}, 8, 1);
                INSERT armazenamento.PacotesEspaco (Codigo, Nome, EspacoBytes, ValorMensal)
                VALUES ({codigo}, N'Pacote de teste', 10000, 9.00);
                """);
            var pacote = await db.Database.SqlQuery<int>($"""
                SELECT PacoteEspacoId AS [Value] FROM armazenamento.PacotesEspaco WHERE Codigo = {codigo}
                """).SingleAsync();

            var rota = $"/api/comercial/assinaturas/{assinatura}/renovacao/adicionais";
            Assert.Null((await titular.GetFromJsonAsync<SelecaoRenovacao>(rota))!.Versao);
            using var ocultada = await terceiro.GetAsync(rota);
            Assert.Equal(HttpStatusCode.NotFound, ocultada.StatusCode);
            using var salva = await titular.PutAsJsonAsync(rota, new { vagas = 2, pacoteEspacoId = pacote });
            Assert.True(salva.IsSuccessStatusCode, await salva.Content.ReadAsStringAsync());
            var selecao = (await salva.Content.ReadFromJsonAsync<SelecaoRenovacao>())!;
            Assert.Equal(8, selecao.Versao!.Length);
            var cotacao = (await titular.GetFromJsonAsync<CotacaoRenovacaoAdicionais>(rota + "/cotacao"))!;
            Assert.Equal(20m, cotacao.ValorPlano);
            Assert.Equal(16m, cotacao.ValorVagas);
            Assert.Equal(9m, cotacao.ValorEspaco);
            Assert.Equal(45m, cotacao.Total);

            using var desatualizada = await titular.PutAsJsonAsync(rota, new { vagas = 1 });
            Assert.Equal(HttpStatusCode.Conflict, desatualizada.StatusCode);
            using var invalida = await titular.PutAsJsonAsync(rota, new { vagas = 1, pacoteEspacoId = int.MaxValue, selecao.Versao });
            Assert.Equal(HttpStatusCode.Conflict, invalida.StatusCode);

            var limpa = rota + "?versao=" + Uri.EscapeDataString(Convert.ToBase64String(selecao.Versao));
            using var removida = await titular.DeleteAsync(limpa);
            Assert.Equal(HttpStatusCode.OK, removida.StatusCode);
            var atual = (await titular.GetFromJsonAsync<SelecaoRenovacao>(rota))!;
            Assert.Equal(0, atual.Vagas);
            Assert.Null(atual.PacoteEspacoId);
            using var antiga = await titular.DeleteAsync(limpa);
            Assert.Equal(HttpStatusCode.Conflict, antiga.StatusCode);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE assinaturas.Assinaturas WHERE AssinaturaId = {assinatura};
                DELETE armazenamento.PacotesEspaco WHERE Codigo = {codigo};
                UPDATE assinaturas.Planos SET ValorMensal = {plano.ValorMensal}, Ativo = {plano.Ativo},
                    DisponivelParaVenda = {plano.DisponivelParaVenda} WHERE PlanoId = {plano.PlanoId};
                IF {temPreco} = 0 DELETE assinaturas.PrecosVagasWeb WHERE PlanoId = {plano.PlanoId};
                ELSE UPDATE assinaturas.PrecosVagasWeb SET ValorMensal = {precoAnterior?.ValorMensal}, Habilitado = {precoAnterior?.Habilitado}
                    WHERE PlanoId = {plano.PlanoId};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }
}
