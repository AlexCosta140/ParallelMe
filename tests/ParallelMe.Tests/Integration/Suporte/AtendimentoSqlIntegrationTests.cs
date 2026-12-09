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
        var chamado = Guid.Empty;
        var administrador = Guid.NewGuid();
        var perfil = Guid.NewGuid();
        try
        {
            db.Usuarios.Add(usuario);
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

            Assert.Equal(ResultadoAtendimento.Proibido, await atendimento.AtenderAsync(Guid.NewGuid(), chamado,
                new() { NovoStatus = "EM_ATENDIMENTO" }, default));
            Assert.Equal(ResultadoAtendimento.TransicaoInvalida, await atendimento.AtenderAsync(usuario.UsuarioId, chamado,
                new() { NovoStatus = "ENCERRADO" }, default));
            Assert.Equal(ResultadoAtendimento.Sucesso, await atendimento.AtenderAsync(usuario.UsuarioId, chamado,
                new() { NovoStatus = "EM_ATENDIMENTO", NotaInterna = true, Mensagem = "Nota restrita" }, default));
            Assert.Equal(ResultadoAtendimento.Sucesso, await atendimento.AtenderAsync(usuario.UsuarioId, chamado,
                new() { NovoStatus = "RESOLVIDO", Mensagem = "Resposta pública" }, default));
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
                DELETE FROM admin.AdministradorPerfis WHERE AdministradorId = {administrador};
                DELETE FROM admin.PerfilPermissoes WHERE PerfilAcessoId = {perfil};
                DELETE FROM admin.Administradores WHERE AdministradorId = {administrador};
                DELETE FROM admin.PerfisAcesso WHERE PerfilAcessoId = {perfil};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
        }
    }
}
