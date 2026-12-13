using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Suporte;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Suporte;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Suporte;

public sealed class SuporteSqlIntegrationTests
{
    [Fact]
    public async Task AtendimentoIsolaChamadosENotasInternas()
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
        var artigo = Guid.NewGuid();
        var slug = $"teste-{artigo:N}";
        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var suporte = new SuporteUsuario(db);
            var categoria = (await suporte.CategoriasAsync(default))[0];
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.Artigos (ArtigoId, CategoriaSuporteId, TipoConteudo, Slug, Titulo, Conteudo, AutorUsuarioId)
                VALUES ({artigo}, {categoria.CategoriaSuporteId}, 'ARTIGO', {slug}, N'Ajuda', N'Conteúdo', {usuario.UsuarioId});
                """);
            Assert.Null(await suporte.ObterArtigoAsync(slug, default));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE suporte.Artigos SET StatusPublicacao = 'PUBLICADO', DataPublicacao = SYSUTCDATETIME()
                WHERE ArtigoId = {artigo};
                """);
            Assert.NotNull(await suporte.ObterArtigoAsync(slug, default));
            Assert.NotEmpty(await suporte.ArtigosAsync(null, 1, default));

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

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT suporte.MensagensChamado (ChamadoId, AutorUsuarioId, TipoAutor, Mensagem, NotaInterna)
                VALUES ({chamado}, {usuario.UsuarioId}, 'SUPORTE', N'Nota interna', 1);
                UPDATE suporte.Chamados
                SET StatusChamadoId = (SELECT StatusChamadoId FROM suporte.StatusChamado WHERE Codigo = 'AGUARDANDO_USUARIO')
                WHERE ChamadoId = {chamado};
                """);
            Assert.Equal(ResultadoMensagemChamado.NaoEncontrado,
                await suporte.ResponderAsync(Guid.NewGuid(), chamado, "Tentativa de outro usuário", default));
            Assert.Equal(ResultadoMensagemChamado.Sucesso,
                await suporte.ResponderAsync(usuario.UsuarioId, chamado, "Mensagem pública", default));
            var mensagens = await suporte.MensagensAsync(usuario.UsuarioId, chamado, 1, default);
            Assert.Equal("Mensagem pública", Assert.Single(mensagens!).Mensagem);
            Assert.Equal("EM_ATENDIMENTO", (await suporte.ObterAsync(usuario.UsuarioId, chamado, default))?.Status);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM suporte.MensagensChamado WHERE ChamadoId = {chamado};
                DELETE FROM suporte.HistoricoChamado WHERE ChamadoId = {chamado};
                DELETE FROM suporte.Chamados WHERE ChamadoId = {chamado};
                DELETE FROM suporte.Artigos WHERE ArtigoId = {artigo};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
        }
    }
}
