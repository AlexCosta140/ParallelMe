using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class IndicadoresAtendimentoSqlIntegrationTests
{
    [Fact]
    public async Task RelatoriosUsamEventosReaisEExigemPermissaoDeSupervisao()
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
            var dia = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
            var inicio = dia.ToDateTime(new TimeOnly(10, 0));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId,
                    Assunto, DescricaoInicial, DataCriacao)
                SELECT {chamado}, {cliente.UsuarioId}, {categoria}, StatusChamadoId, N'Teste', N'Métricas', {inicio}
                FROM suporte.StatusChamado WHERE Codigo = 'EM_ATENDIMENTO';
                INSERT suporte.MetasAtendimento (CategoriaId, MinutosResposta, MinutosResolucao, Ativa, VigenteEm, OperadorId)
                VALUES ({categoria}, 10, 25, 1, DATEADD(hour, -1, {inicio}), {operador.UsuarioId});
                INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna, DataCriacao)
                VALUES ({chamado}, {operador.UsuarioId}, 'SUPORTE', N'Nota', 1, DATEADD(minute, 1, {inicio})),
                       ({chamado}, {operador.UsuarioId}, 'SUPORTE', N'Resposta pública', 0, DATEADD(minute, 15, {inicio})),
                       ({chamado}, {cliente.UsuarioId}, 'USUARIO', N'Retorno', 0, DATEADD(minute, 17, {inicio}));
                INSERT suporte.HistoricoChamado (ChamadoId, TipoEvento, StatusAnteriorId, StatusNovoId, DataEvento)
                SELECT {chamado}, 'ALTERACAO_STATUS', anterior.StatusChamadoId, novo.StatusChamadoId, DATEADD(minute, 20, {inicio})
                FROM suporte.StatusChamado anterior CROSS JOIN suporte.StatusChamado novo
                WHERE anterior.Codigo = 'EM_ATENDIMENTO' AND novo.Codigo = 'RESOLVIDO'
                UNION ALL
                SELECT {chamado}, 'ALTERACAO_STATUS', anterior.StatusChamadoId, novo.StatusChamadoId, DATEADD(minute, 30, {inicio})
                FROM suporte.StatusChamado anterior CROSS JOIN suporte.StatusChamado novo
                WHERE anterior.Codigo = 'RESOLVIDO' AND novo.Codigo = 'EM_ATENDIMENTO';
                INSERT suporte.AvaliacoesChamado (ChamadoId, Estrelas, AvaliadoEm) VALUES ({chamado}, 5, DATEADD(minute, 21, {inicio}));
                INSERT suporte.AtribuicoesChamado (ChamadoId, OperadorId, ResponsavelId, DataEvento)
                VALUES ({chamado}, {operador.UsuarioId}, {operador.UsuarioId}, {inicio});
                """);

            const string raiz = "/api/admin/suporte/indicadores";
            var filtroDia = $"?de={dia:yyyy-MM-dd}&ate={dia:yyyy-MM-dd}&categoria={categoria}";
            await Conferir(titular.GetAsync(raiz + "/volume-diario" + filtroDia), HttpStatusCode.Forbidden);
            await Conferir(supervisor.GetAsync(raiz + $"/volume-diario?de={dia.AddDays(-90):yyyy-MM-dd}&ate={dia:yyyy-MM-dd}"),
                HttpStatusCode.BadRequest);
            Assert.Equal(new(dia, 1, 1, 0), await Ler<VolumeDiaSuporte>(supervisor, raiz + "/volume-diario" + filtroDia));
            Assert.Equal(new(10, 1), await Ler<DemandaHoraSuporte>(supervisor, raiz + "/demanda-por-hora" + filtroDia));
            Assert.Equal(new("APP", 1), await Ler<DemandaOrigemSuporte>(supervisor, raiz + "/demanda-por-origem" + filtroDia));
            Assert.Equal(new(dia, 1, 1, 1), await Ler<AtividadeDiaSuporte>(supervisor, raiz + "/atividade-mensagens" + filtroDia));
            Assert.Equal(new(dia, 1, 15), await Ler<TempoDiaSuporte>(supervisor, raiz + "/tempo-primeira-resposta" + filtroDia));
            Assert.Equal(new(dia, 1, 20), await Ler<TempoDiaSuporte>(supervisor, raiz + "/tempo-resolucao" + filtroDia));
            Assert.Equal(new(categoria, 1, 1), await Ler<ReaberturasCategoriaSuporte>(supervisor, raiz + "/reaberturas-por-categoria" + filtroDia));
            Assert.Equal(new(categoria, 5, 1), await Ler<SatisfacaoCategoriaSuporte>(supervisor, raiz + "/satisfacao-por-categoria" + filtroDia));
            Assert.Equal(new(categoria, 0, 1, 0, 1, 0, 0), await Ler<CumprimentoCategoriaSuporte>(supervisor, raiz + "/cumprimento-por-categoria" + filtroDia));
            var idade = await Ler<IdadeFilaSuporte>(supervisor, raiz + $"/idade-fila?categoria={categoria}");
            Assert.Equal("EM_ATENDIMENTO", idade.Status);
            Assert.Equal(1, idade.AteUmDia + idade.AteTresDias);
            Assert.Equal(new(operador.UsuarioId, 0, 1, 0), await Ler<CargaAtendenteSuporte>(supervisor, raiz + $"/carga-por-atendente?categoria={categoria}"));
            Assert.Equal(new(dia, 1, 0, 0), await Ler<AtribuicoesDiaSuporte>(supervisor, raiz + "/atribuicoes-diarias" + filtroDia));
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE suporte.MetasAtendimento WHERE CategoriaId = {categoria};
                DELETE suporte.HistoricoChamado WHERE ChamadoId = {chamado};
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

    private static async Task<T> Ler<T>(HttpClient cliente, string rota)
    {
        using var resposta = await cliente.GetAsync(rota);
        Assert.True(resposta.IsSuccessStatusCode, $"{rota} retornou {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
        return Assert.Single((await resposta.Content.ReadFromJsonAsync<T[]>())!);
    }

    private static async Task Conferir(Task<HttpResponseMessage> chamada, HttpStatusCode esperado)
    {
        using var resposta = await chamada;
        Assert.Equal(esperado, resposta.StatusCode);
    }
}
