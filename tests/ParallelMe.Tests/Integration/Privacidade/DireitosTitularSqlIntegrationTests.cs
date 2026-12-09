using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Privacidade;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Notificacoes;
using ParallelMe.Infrastructure.Repositories.Privacidade;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Privacidade;

public sealed class DireitosTitularSqlIntegrationTests
{
    [Fact]
    public async Task IsolaSolicitacoesConsentimentosENotificacoesPorConta()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var email = $"direitos-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("DireitosTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        var uid = usuario.UsuarioId;
        var externo = Guid.NewGuid();
        var consentimento = Guid.NewGuid();
        var notificacao = Guid.NewGuid();

        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var direitos = new DireitosTitular(db);
            var solicitacao = await direitos.AbrirAsync(uid, new() { Tipo = "ACESSO", Descricao = "Cópia" }, default);
            Assert.Null(await direitos.ObterAsync(externo, solicitacao, default));
            Assert.Equal(ResultadoDireito.NaoEncontrado, await direitos.CancelarAsync(externo, solicitacao, default));
            Assert.Equal(ResultadoDireito.Sucesso, await direitos.CancelarAsync(uid, solicitacao, default));
            Assert.Equal(ResultadoDireito.Sucesso, await direitos.CancelarAsync(uid, solicitacao, default));
            Assert.Equal("CANCELADA", Assert.Single(await direitos.ListarAsync(uid, 1, default)).StatusSolicitacao);
            Assert.Equal(2, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM privacidade.HistoricoSolicitacoesPrivacidade
                WHERE SolicitacaoPrivacidadeId = {solicitacao}
                """).SingleAsync());

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT privacidade.Consentimentos
                    (ConsentimentoId, UsuarioId, TipoConsentimentoId, StatusConsentimento, BaseLegal, OrigemColeta)
                SELECT {consentimento}, {uid}, TipoConsentimentoId, 'CONCEDIDO', 'CONSENTIMENTO', 'CONFIGURACAO'
                FROM privacidade.TiposConsentimento WHERE Codigo = 'COMUNICACOES_MARKETING';

                INSERT notificacoes.Notificacoes
                    (NotificacaoId, UsuarioId, TipoNotificacaoId, Titulo, Mensagem, Prioridade)
                SELECT {notificacao}, {uid}, TipoNotificacaoId, N'Senha alterada', N'Aviso', 'CRITICA'
                FROM notificacoes.Tipos WHERE Codigo = 'ALTERACAO_SENHA';
                """);
            Assert.Equal(ResultadoDireito.NaoEncontrado, await direitos.RevogarAsync(externo, consentimento, default));
            Assert.Equal(ResultadoDireito.Sucesso, await direitos.RevogarAsync(uid, consentimento, default));
            Assert.Equal("REVOGADO", Assert.Single(await direitos.ConsentimentosAsync(uid, 1, default)).StatusConsentimento);

            var notificacoes = new NotificacoesUsuario(db);
            Assert.Empty(await notificacoes.ListarAsync(externo, 1, false, false, default));
            Assert.False(await notificacoes.MarcarLidaAsync(externo, notificacao, default));
            Assert.Equal(1, await notificacoes.ContarNaoLidasAsync(uid, default));
            Assert.True(await notificacoes.MarcarLidaAsync(uid, notificacao, default));
            Assert.True(await notificacoes.ArquivarAsync(uid, notificacao, true, default));
            Assert.Empty(await notificacoes.ListarAsync(uid, 1, false, false, default));
            Assert.True(Assert.Single(await notificacoes.ListarAsync(uid, 1, false, true, default)).Lida);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM privacidade.HistoricoSolicitacoesPrivacidade WHERE SolicitacaoPrivacidadeId IN
                    (SELECT SolicitacaoPrivacidadeId FROM privacidade.SolicitacoesPrivacidade WHERE UsuarioId = {uid});
                DELETE FROM privacidade.SolicitacoesPrivacidade WHERE UsuarioId = {uid};
                DELETE FROM privacidade.HistoricoConsentimentos WHERE UsuarioId = {uid};
                DELETE FROM privacidade.Consentimentos WHERE UsuarioId = {uid};
                DELETE FROM notificacoes.Notificacoes WHERE UsuarioId = {uid};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == uid).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == uid).ExecuteDeleteAsync();
        }
    }
}
