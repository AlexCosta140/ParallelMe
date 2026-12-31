using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using static ParallelMe.Tests.Integration.Vidas.MidiaExtratoArmazenamentoSqlIntegrationTests;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class PrioridadesAtendimentoSqlIntegrationTests
{
    [Fact]
    public async Task PriorizaChamadosComHistoricoEListaSomenteAcompanhamentosProprios()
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
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Chamados (ChamadoId, UsuarioSolicitanteId, CategoriaSuporteId, StatusChamadoId,
                    Assunto, DescricaoInicial)
                SELECT {chamado}, {cliente.UsuarioId}, {categoria}, StatusChamadoId, N'Teste', N'Organização'
                FROM suporte.StatusChamado WHERE Codigo = 'ABERTO';
                """);
            var rota = $"/api/admin/suporte/chamados/{chamado}";
            const string listagem = "/api/admin/suporte/chamados/acompanhados";
            var prioridade = rota + "/prioridade";
            var acompanhamento = rota + "/acompanhamento";
            await Conferir(titular.GetAsync(prioridade), HttpStatusCode.Forbidden);
            var antes = (await supervisor.GetFromJsonAsync<PrioridadeChamado>(prioridade))!;
            Assert.Equal("NORMAL", antes.Prioridade);
            await Conferir(supervisor.PutAsJsonAsync(prioridade, new { prioridade = "CRITICA", antes.Versao, motivo = "Bloqueio de acesso" }),
                HttpStatusCode.NoContent);
            await Conferir(supervisor.PutAsJsonAsync(prioridade, new { prioridade = "NORMAL", antes.Versao, motivo = "Concorrente" }),
                HttpStatusCode.Conflict);
            var revisao = Assert.Single((await supervisor.GetFromJsonAsync<PrioridadeAnterior[]>(prioridade + "/historico"))!);
            Assert.Equal("NORMAL", revisao.Anterior);
            Assert.Equal("CRITICA", revisao.Nova);
            Assert.Contains((await supervisor.GetFromJsonAsync<ChamadoPrioritario[]>("/api/admin/suporte/fila/prioridades?prioridade=CRITICA"))!,
                c => c.ChamadoId == chamado);

            Assert.False((await supervisor.GetFromJsonAsync<ChamadoAcompanhado>(acompanhamento))!.Seguindo);
            await Conferir(supervisor.PutAsync(acompanhamento, null), HttpStatusCode.NoContent);
            await Conferir(supervisor.PutAsync(acompanhamento, null), HttpStatusCode.NoContent);
            Assert.True((await supervisor.GetFromJsonAsync<ChamadoAcompanhado>(acompanhamento))!.Seguindo);
            Assert.Equal(chamado, Assert.Single((await supervisor.GetFromJsonAsync<ChamadoPrioritario[]>(listagem))!).ChamadoId);
            await Conferir(titular.DeleteAsync(acompanhamento), HttpStatusCode.Forbidden);
            await Conferir(supervisor.DeleteAsync(acompanhamento), HttpStatusCode.NoContent);
            Assert.Empty((await supervisor.GetFromJsonAsync<ChamadoPrioritario[]>(listagem))!);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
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
        Assert.True(esperado == resposta.StatusCode,
            $"Esperado {esperado}, recebido {resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
    }
}
