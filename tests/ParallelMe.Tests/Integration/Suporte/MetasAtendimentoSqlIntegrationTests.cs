using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class MetasAtendimentoSqlIntegrationTests
{
    [Fact]
    public async Task PrazoPreservaMetaDaAberturaEIgnoraNotasInternas()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        var opcoes = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(conexao).Options;
        await using var db = new ParallelMeDbContext(opcoes);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var operador = NovoUsuario();
        var cliente = NovoUsuario();
        var administrador = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        var chamado = Guid.NewGuid();
        var codigo = Guid.NewGuid().ToString("N");
        short categoria = 0;
        using var fabrica = new FabricaApi(conexao, opcoes);
        using var supervisor = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var titular = fabrica.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

        try
        {
            db.AddRange(operador, cliente);
            await db.SaveChangesAsync();
            var sessaoOperador = Sessao.Criar(operador.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            var sessaoCliente = Sessao.Criar(cliente.UsuarioId, null, null, null, DateTime.UtcNow.AddMinutes(30));
            db.AddRange(sessaoOperador, sessaoCliente);
            await db.SaveChangesAsync();
            Autenticar(supervisor, sessaoOperador);
            Autenticar(titular, sessaoCliente);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Categorias (Codigo, Nome) VALUES ({codigo}, N'Categoria para prazo');
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({administrador}, {operador.UsuarioId});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {codigo}, N'Supervisor de teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({administrador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo IN ('SUPORTE.ATENDER','SUPORTE.GERIR_FILA');
                """);
            categoria = await db.Database.SqlQuery<short>($"SELECT CategoriaSuporteId AS [Value] FROM suporte.Categorias WHERE Codigo = {codigo}").SingleAsync();
            const string admin = "/api/admin/suporte";
            var rota = $"{admin}/metas-atendimento/{categoria}";
            var prazo = $"/api/suporte/chamados/{chamado}/prazo";
            await Conferir(titular.GetAsync(rota), HttpStatusCode.Forbidden);
            Assert.Equal(0, (await supervisor.GetFromJsonAsync<MetaAtendimento>(rota))!.Versao);
            var primeira = await Ler<MetaAtendimento>(supervisor.PutAsJsonAsync(rota,
                new { versao = 0, minutosResposta = 1, minutosResolucao = 60 }));

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @abertura datetime2(3) = DATEADD(minute, -2, SYSUTCDATETIME());
                UPDATE suporte.MetasAtendimento SET VigenteEm = DATEADD(second, -1, @abertura) WHERE Versao = {primeira.Versao};
                INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId,
                    Assunto, DescricaoInicial, DataCriacao)
                SELECT {chamado}, {cliente.UsuarioId}, {categoria}, StatusChamadoId, N'Teste', N'Prazo', @abertura
                FROM suporte.StatusChamado WHERE Codigo = 'ABERTO';
                INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna)
                VALUES ({chamado}, {operador.UsuarioId}, 'SUPORTE', N'Nota restrita', 1);
                """);

            var original = (await titular.GetFromJsonAsync<PrazoChamado>(prazo))!;
            Assert.Null(original.RespondidoEm);
            Assert.True(original.RespostaVencida);
            await Conferir(supervisor.GetAsync(prazo), HttpStatusCode.NotFound);
            Assert.Contains((await supervisor.GetFromJsonAsync<PrazoChamado[]>($"{admin}/prazos/vencidos?categoria={categoria}"))!,
                p => p.ChamadoId == chamado);

            var segunda = await Ler<MetaAtendimento>(supervisor.PutAsJsonAsync(rota,
                new { primeira.Versao, minutosResposta = 30, minutosResolucao = 90 }));
            await Conferir(supervisor.DeleteAsync($"{rota}?versao={primeira.Versao}"), HttpStatusCode.Conflict);
            using var desativada = await supervisor.DeleteAsync($"{rota}?versao={segunda.Versao}");
            Assert.Equal(HttpStatusCode.OK, desativada.StatusCode);
            Assert.False((await desativada.Content.ReadFromJsonAsync<MetaAtendimento>())!.Ativa);
            Assert.Equal(3, (await supervisor.GetFromJsonAsync<VersaoMetaAtendimento[]>($"{rota}/historico"))!.Length);
            Assert.Contains((await supervisor.GetFromJsonAsync<MetaAtendimento[]>($"{admin}/metas-atendimento"))!,
                m => m.CategoriaId == categoria && !m.Ativa);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna)
                VALUES ({chamado}, {operador.UsuarioId}, 'SUPORTE', N'Resposta pública', 0);
                """);
            var respondido = (await supervisor.GetFromJsonAsync<PrazoChamado>($"{admin}/chamados/{chamado}/prazo"))!;
            Assert.Equal(original.RespostaAte, respondido.RespostaAte);
            Assert.NotNull(respondido.RespondidoEm);
            Assert.False(respondido.RespostaVencida);
            var resumo = (await supervisor.GetFromJsonAsync<ResumoPrazosChamados>($"{admin}/prazos/resumo?categoria={categoria}"))!;
            Assert.Equal(1, resumo.ComMeta);
            Assert.Equal(1, resumo.RespostasAtrasadas);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE suporte.MensagensChamado WHERE ChamadoId = {chamado};
                DELETE suporte.Chamados WHERE ChamadoId = {chamado};
                DELETE suporte.Categorias WHERE Codigo = {codigo};
                DELETE admin.AdministradorPerfis WHERE AdministradorId = {administrador};
                DELETE admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE admin.Administradores WHERE AdministradorId = {administrador};
                DELETE admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                DELETE seguranca.Sessoes WHERE UsuarioId IN ({operador.UsuarioId}, {cliente.UsuarioId});
                DELETE usuarios.Credenciais WHERE UsuarioId IN ({operador.UsuarioId}, {cliente.UsuarioId});
                DELETE usuarios.Usuarios WHERE UsuarioId IN ({operador.UsuarioId}, {cliente.UsuarioId});
                """);
        }
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }

    private static async Task<T> Ler<T>(Task<HttpResponseMessage> chamada)
    {
        using var resposta = await chamada;
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return Assert.IsType<T>(await resposta.Content.ReadFromJsonAsync<T>());
    }
}
