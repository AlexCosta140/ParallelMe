using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class AtendimentoSqlIntegrationTests
{
    [Fact]
    public async Task AtendimentoRequerPermissaoEAuditaMudancas()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var senha = new PasswordHasher().GerarHash("SuporteTeste741!abc");
        var email = $"suporte-{Guid.NewGuid():N}@parallelme.local";
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        var emailAtendente = $"atendente-{Guid.NewGuid():N}@parallelme.local";
        var atendente = Usuario.Criar("João", "Teste", emailAtendente, emailAtendente.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        atendente.ConfirmarEmail();
        var chamado = Guid.Empty;
        var outroAdmin = Guid.NewGuid();
        var administrador = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        try
        {
            db.Usuarios.AddRange(usuario, atendente);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var suporte = new SuporteUsuario(db);
            var categoria = (await suporte.CategoriasAsync(default))[0];
            var atendimento = new AtendimentoSuporte(db);
            Assert.Null(await atendimento.ListarAsync(usuario.UsuarioId, null, 1, default));

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({administrador}, {usuario.UsuarioId});
                INSERT admin.PerfisAcesso (PerfilAcessoId, Codigo, Nome) VALUES ({perfil}, {perfil.ToString("N")}, N'Teste');
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({administrador}, {perfil});
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SUPORTE.ATENDER';
                """);
            chamado = (await suporte.AbrirAsync(usuario.UsuarioId, new()
            {
                CategoriaSuporteId = categoria.CategoriaSuporteId,
                Assunto = "Preciso de ajuda",
                Descricao = "Descrição do problema"
            }, default))!.Value;
            var detalhe = await suporte.ObterAsync(usuario.UsuarioId, chamado, default);
            Assert.NotNull(detalhe);
            Assert.True(detalhe.NumeroProtocolo > 0);
            Assert.Single((await suporte.HistoricoAsync(usuario.UsuarioId, chamado, 1, default))!);
            Assert.Null(await suporte.ObterAsync(Guid.NewGuid(), chamado, default));

            var triagem = new TriagemSuporte(db, TimeProvider.System);
            Assert.False(await triagem.PodeAtenderAsync(atendente.UsuarioId, default));
            Assert.Equal(ResultadoTriagem.Proibido,
                (await triagem.AtribuirAsync(atendente.UsuarioId, chamado, atendente.UsuarioId, 0, default)).Resultado);
            Assert.False((await triagem.SituacaoAsync(usuario.UsuarioId, chamado, default))!.PodeAvaliar);
            Assert.Equal(ResultadoTriagem.Conflito, (await triagem.AvaliarAsync(usuario.UsuarioId, chamado, 5, default)).Resultado);
            Assert.Contains(await triagem.FilaAsync(usuario.UsuarioId, "ABERTO", "SEM_ATENDENTE", 1, default), c => c.ChamadoId == chamado);
            Assert.Contains(await triagem.ResumoAsync(usuario.UsuarioId, default), r => r.Status == "ABERTO" && r.SemAtendente > 0);

            var assumido = (await triagem.AtribuirAsync(usuario.UsuarioId, chamado, usuario.UsuarioId, 0, default)).Chamado!;
            Assert.Equal(usuario.UsuarioId, assumido.ResponsavelId);
            Assert.False(assumido.SemAtendente);
            Assert.Equal(ResultadoTriagem.Conflito,
                (await triagem.AtribuirAsync(usuario.UsuarioId, chamado, null, 0, default)).Resultado);
            Assert.False(await triagem.PodeGerirAsync(usuario.UsuarioId, default));
            Assert.Equal(ResultadoTriagem.Proibido, (await triagem.AtribuirAsync(usuario.UsuarioId, chamado,
                atendente.UsuarioId, assumido.VersaoAtribuicao, default)).Resultado);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.PerfilPermissoes (PerfilAcessoId, PermissaoId)
                SELECT {perfil}, PermissaoId FROM admin.Permissoes WHERE Codigo = 'SUPORTE.GERIR_FILA';
                """);
            Assert.True(await triagem.PodeGerirAsync(usuario.UsuarioId, default));
            Assert.Equal(ResultadoTriagem.AtendenteIndisponivel, (await triagem.AtribuirAsync(usuario.UsuarioId, chamado,
                atendente.UsuarioId, assumido.VersaoAtribuicao, default)).Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT admin.Administradores (AdministradorId, UsuarioId) VALUES ({outroAdmin}, {atendente.UsuarioId});
                INSERT admin.AdministradorPerfis (AdministradorId, PerfilAcessoId) VALUES ({outroAdmin}, {perfil});
                """);
            Assert.Contains(await triagem.AtendentesAsync(1, default), a => a.UsuarioId == atendente.UsuarioId && a.Nome == "João Teste");
            var transferido = (await triagem.AtribuirAsync(usuario.UsuarioId, chamado, atendente.UsuarioId,
                assumido.VersaoAtribuicao, default)).Chamado!;
            Assert.Equal(atendente.UsuarioId, transferido.ResponsavelId);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE admin.Administradores SET Ativo = 0 WHERE AdministradorId = {outroAdmin};");
            Assert.True((await triagem.ObterAsync(chamado, default))!.SemAtendente);
            var liberado = (await triagem.AtribuirAsync(usuario.UsuarioId, chamado, null, transferido.VersaoAtribuicao, default)).Chamado!;
            Assert.Null(liberado.ResponsavelId);
            Assert.Equal(3, (await triagem.HistoricoAsync(chamado, 1, default))!.Count);

            Assert.Equal(ResultadoAtendimento.Proibido, await atendimento.AtenderAsync(Guid.NewGuid(), chamado,
                new() { NovoStatus = "EM_ATENDIMENTO" }, default));
            Assert.Equal(ResultadoAtendimento.TransicaoInvalida, await atendimento.AtenderAsync(usuario.UsuarioId, chamado,
                new() { NovoStatus = "ENCERRADO" }, default));
            Assert.Equal(ResultadoAtendimento.Sucesso, await atendimento.AtenderAsync(usuario.UsuarioId, chamado,
                new() { NovoStatus = "EM_ATENDIMENTO", NotaInterna = true, Mensagem = "Nota restrita" }, default));
            Assert.Equal(ResultadoAtendimento.Sucesso, await atendimento.AtenderAsync(usuario.UsuarioId, chamado,
                new() { NovoStatus = "RESOLVIDO", Mensagem = "Resposta pública" }, default));
            Assert.True((await triagem.SituacaoAsync(usuario.UsuarioId, chamado, default))!.PodeAvaliar);
            Assert.Null(await triagem.SituacaoAsync(atendente.UsuarioId, chamado, default));
            Assert.Equal(ResultadoTriagem.NaoEncontrado, (await triagem.AvaliarAsync(atendente.UsuarioId, chamado, 1, default)).Resultado);
            var totaisAntes = await triagem.ResumoAvaliacoesAsync(1, default);
            var avaliacao = await triagem.AvaliarAsync(usuario.UsuarioId, chamado, 5, default);
            Assert.Equal(ResultadoTriagem.Sucesso, avaliacao.Resultado);
            Assert.Equal(avaliacao, await triagem.AvaliarAsync(usuario.UsuarioId, chamado, 5, default));
            Assert.Equal(ResultadoTriagem.Conflito, (await triagem.AvaliarAsync(usuario.UsuarioId, chamado, 4, default)).Resultado);
            Assert.Equal(new SituacaoAvaliacao(false, avaliacao.Avaliacao), await triagem.SituacaoAsync(usuario.UsuarioId, chamado, default));
            Assert.Equal(totaisAntes.Cinco + 1, (await triagem.ResumoAvaliacoesAsync(1, default)).Cinco);
            var mensagens = await atendimento.MensagensAsync(usuario.UsuarioId, chamado, 1, default);
            Assert.Equal(2, mensagens.Mensagens.Count);
            Assert.Equal("Resposta pública", Assert.Single((await suporte.MensagensAsync(usuario.UsuarioId, chamado, 1, default))!).Mensagem);
            Assert.Single((await atendimento.ListarAsync(usuario.UsuarioId, "RESOLVIDO", 1, default))!, c => c.ChamadoId == chamado);
            Assert.Equal(2, await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM admin.AuditoriaAdministrativa
                WHERE AdministradorUsuarioId = {usuario.UsuarioId} AND EntidadeId = {chamado.ToString("D")}
                """).SingleAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM suporte.MensagensChamado WHERE ChamadoId = {chamado};
                DELETE FROM suporte.HistoricoChamado WHERE ChamadoId = {chamado};
                DELETE FROM suporte.Chamados WHERE ChamadoId = {chamado};
                DELETE FROM admin.AuditoriaAdministrativa WHERE AdministradorUsuarioId = {usuario.UsuarioId};
                DELETE FROM admin.AdministradorPerfis WHERE AdministradorId IN ({administrador}, {outroAdmin});
                DELETE FROM admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE FROM admin.Administradores WHERE AdministradorId IN ({administrador}, {outroAdmin});
                DELETE FROM admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId || c.UsuarioId == atendente.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId || u.UsuarioId == atendente.UsuarioId).ExecuteDeleteAsync();
        }
    }
}
