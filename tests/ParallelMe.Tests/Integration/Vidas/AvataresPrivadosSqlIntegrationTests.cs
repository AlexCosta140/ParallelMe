using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.IA;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Vidas;

[Collection("Comercial SQL exclusivo")]
public sealed class AvataresPrivadosSqlIntegrationTests
{
    [Fact]
    public async Task GeraComConsentimentoProtegeImagemELiberaCreditoEmFalha()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var autor = NovoUsuario();
        var outro = NovoUsuario();
        var vida = Guid.NewGuid();
        var modelo = Guid.NewGuid();
        var configuracao = Guid.NewGuid();
        const string parametros = """{"creditosPorResposta":5}""";
        var operacao = Guid.NewGuid();
        var falha = Guid.NewGuid();
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+rTAAAAABJRU5ErkJggg==");
        var remoto = new ProvedorSimulado(png);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenAI:AvataresHabilitados"] = "true",
            ["OpenAI:ApiKey"] = "somente-teste"
        }).Build();
        using var http = new HttpClient(remoto);
        using var baseApi = new FabricaApi(conexao, opcoes);
        using var fabrica = baseApi.WithWebHostBuilder(host => host.ConfigureTestServices(servicos =>
        {
            servicos.RemoveAll<IProvedorAvatares>();
            servicos.AddSingleton<IProvedorAvatares>(new ProvedorAvatares(http, config));
        }));
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var leitor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "B");
        var inicio = DateTime.UtcNow.AddDays(-1);
        var fim = inicio.AddDays(20);
        var funcao = await db.Database.SqlQueryRaw<Guid>("SELECT FuncaoId AS [Value] FROM ia.Funcoes WHERE Codigo = 'AVATAR'").SingleAsync();
        var provedor = await db.Database.SqlQueryRaw<Guid>("SELECT ProvedorId AS [Value] FROM ia.Provedores WHERE Codigo = 'OPENAI'").SingleAsync();
        var anterior = await db.Database.SqlQuery<Guid>($"""
            SELECT ConfiguracaoPlanoId AS [Value] FROM ia.ConfiguracoesPlano
            WHERE CodigoPlano = 'B' AND FuncaoId = {funcao} AND Ativa = 1
            """).SingleOrDefaultAsync();
        try
        {
            db.AddRange(autor, outro, new Vida { VidaId = vida, Nome = "Vida para avatar", StatusVida = StatusVidaEnum.Ativa,
                DataCriacao = DateTime.UtcNow });
            await db.SaveChangesAsync();
            var sessao = Sessao.Criar(autor.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoLeitor = Sessao.Criar(outro.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessao, sessaoLeitor,
                new ParticipanteVida { ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = autor.UsuarioId,
                    Papel = PapelParticipanteVidaEnum.Proprietario, DataEntrada = DateTime.UtcNow },
                new ParticipanteVida { ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = outro.UsuarioId,
                    Papel = PapelParticipanteVidaEnum.Leitor, DataEntrada = DateTime.UtcNow },
                new Assinatura
                {
                    AssinaturaId = Guid.NewGuid(), UsuarioId = autor.UsuarioId, PlanoId = plano.PlanoId,
                    StatusAssinatura = "ATIVA", DataContratacao = inicio, DataInicioVigencia = inicio, DataFimPeriodoAtual = fim
                });
            await db.SaveChangesAsync();
            Autenticar(titular, sessao);
            Autenticar(leitor, sessaoLeitor);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT usuarios.FotosPerfil (UsuarioId, TipoMime, Conteudo) VALUES ({autor.UsuarioId}, 'image/png', {png});
                UPDATE ia.ConfiguracoesPlano SET Ativa = 0 WHERE ConfiguracaoPlanoId = {anterior};
                INSERT ia.Modelos (ModeloId, ProvedorId, CodigoModelo, NomeExibicao, SuportaTexto, SuportaImagem)
                VALUES ({modelo}, {provedor}, {modelo.ToString("N")}, N'Imagem teste', 0, 1);
                INSERT ia.ConfiguracoesPlano (ConfiguracaoPlanoId, CodigoPlano, FuncaoId, ModeloId, ParametrosJson)
                VALUES ({configuracao}, 'B', {funcao}, {modelo}, {parametros});
                INSERT ia.CiclosCreditos (UsuarioId, IdentificadorCiclo, CodigoPlano, DataInicio, DataFim,
                    CreditosConcedidos, CreditosRestantes) VALUES ({autor.UsuarioId}, NEWID(), 'B', {inicio}, {fim}, 12, 12);
                INSERT ia.SaldosCreditosAdicionais (UsuarioId, CreditosDisponiveis) VALUES ({autor.UsuarioId}, 0);
                """);
            var rota = $"/api/vidas/{vida}/avatares";
            var opcoesAvatar = (await titular.GetFromJsonAsync<OpcoesAvatar>(rota + "/opcoes"))!;
            Assert.True(opcoesAvatar.Disponivel);
            Assert.True(opcoesAvatar.TemFoto);
            Assert.Equal(5L, opcoesAvatar.CreditosPorGeracao);
            var pedido = new { operacaoId = operacao, estilo = "AQUARELA", autorizaUsoDaFoto = true };
            await Conferir(titular.PostAsJsonAsync(rota, pedido with { autorizaUsoDaFoto = false }), HttpStatusCode.BadRequest);
            Assert.Equal(0, remoto.Chamadas);

            await Conferir(titular.PostAsJsonAsync(rota, pedido), HttpStatusCode.Created);
            await Conferir(titular.PostAsJsonAsync(rota, pedido), HttpStatusCode.Created);
            Assert.Equal(1, remoto.Chamadas);
            Assert.Equal(operacao, Assert.Single((await titular.GetFromJsonAsync<AvatarPrivado[]>(rota))!).OperacaoId);
            Assert.Empty((await leitor.GetFromJsonAsync<AvatarPrivado[]>(rota))!);
            var imagem = rota + "/" + operacao;
            await Conferir(leitor.GetAsync(imagem), HttpStatusCode.NotFound);
            Assert.Equal(png, await titular.GetByteArrayAsync(imagem));
            await Conferir(leitor.DeleteAsync(imagem), HttpStatusCode.NotFound);
            await Conferir(titular.DeleteAsync(imagem), HttpStatusCode.NoContent);
            Assert.Equal("DESCARTADO", (await titular.GetFromJsonAsync<AvatarPrivado>(imagem))!.Estado);

            remoto.Falhar = true;
            await Conferir(titular.PostAsJsonAsync(rota, pedido with { operacaoId = falha }), HttpStatusCode.BadGateway);
            Assert.Equal(2, remoto.Chamadas);
            Assert.Equal(7L, await db.Database.SqlQuery<long>($"""
                SELECT CreditosRestantes AS [Value] FROM ia.CiclosCreditos WHERE UsuarioId = {autor.UsuarioId}
                """).SingleAsync());
            Assert.Null(await db.Database.SqlQuery<byte[]>($"""
                SELECT Imagem AS [Value] FROM ia.AvataresPrivados WHERE OperacaoId = {operacao} AND Imagem IS NOT NULL
                """).SingleOrDefaultAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE ia.AvataresPrivados WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.MovimentacoesCreditos WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.Consumo WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.CiclosCreditos WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.SaldosCreditosAdicionais WHERE UsuarioId = {autor.UsuarioId};
                DELETE ia.ConfiguracoesPlano WHERE ConfiguracaoPlanoId = {configuracao};
                UPDATE ia.ConfiguracoesPlano SET Ativa = 1 WHERE ConfiguracaoPlanoId = {anterior};
                DELETE ia.Modelos WHERE ModeloId = {modelo};
                DELETE assinaturas.Assinaturas WHERE UsuarioId = {autor.UsuarioId};
                DELETE usuarios.FotosPerfil WHERE UsuarioId = {autor.UsuarioId};
                DELETE vidas.Participantes WHERE VidaId = {vida};
                DELETE vidas.Vidas WHERE VidaId = {vida};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({autor.UsuarioId}, {outro.UsuarioId});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> tarefa, HttpStatusCode status)
    {
        using var resposta = await tarefa;
        Assert.True(resposta.StatusCode == status,
            $"Esperado {status}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }

    private sealed class ProvedorSimulado(byte[] imagem) : HttpMessageHandler
    {
        public int Chamadas { get; private set; }
        public bool Falhar { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chamadas++;
            Assert.Equal("/v1/images/edits", request.RequestUri?.AbsolutePath);
            var multipart = Assert.IsType<MultipartFormDataContent>(request.Content);
            using var referencia = Assert.Single(multipart, p => p.Headers.ContentType?.MediaType == "image/png");
            Assert.Equal(imagem, await referencia.ReadAsByteArrayAsync(ct));
            return Falhar ? new(HttpStatusCode.ServiceUnavailable) : new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { data = new[] { new { b64_json = Convert.ToBase64String(imagem) } } })
            };
        }
    }
}
