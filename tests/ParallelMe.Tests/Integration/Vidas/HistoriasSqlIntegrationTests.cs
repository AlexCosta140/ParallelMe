using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class HistoriasSqlIntegrationTests
{
    [Fact]
    public async Task ProtegeHistoriasPrivadasEVersoesAnterioresERejeitaEdicaoObsoleta()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var leitor = CriarUsuario();
        var vida = Guid.NewGuid();
        try
        {
            db.AddRange(autor, leitor, new Vida
            {
                VidaId = vida,
                Nome = "Teste de histórias",
                StatusVida = StatusVidaEnum.Ativa,
                DataCriacao = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            db.AddRange(Participacao(vida, autor.UsuarioId, PapelParticipanteVidaEnum.Proprietario),
                Participacao(vida, leitor.UsuarioId, PapelParticipanteVidaEnum.Leitor));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var repo = new HistoriaRepository(db);
            var (resultado, historia) = await repo.GravarAsync(autor.UsuarioId, vida, null,
                new() { Titulo = "Relato privado", Conteudo = "Texto privado", Classificacao = 1, Privada = true },
                default);
            Assert.Equal(ResultadoGravacaoHistoria.Sucesso, resultado);
            Assert.Null(await repo.ObterAsync(leitor.UsuarioId, vida, historia, default));
            Assert.Null(await repo.HistoricoAsync(leitor.UsuarioId, vida, historia, 1, default));
            var encontradas = await repo.ListarAsync(leitor.UsuarioId, vida,
                new("privado", null, null, null), 1, default);
            Assert.NotNull(encontradas);
            Assert.Empty(encontradas);
            Assert.Null(await repo.ObterAsync(autor.UsuarioId, Guid.NewGuid(), historia, default));

            var inicial = await repo.ObterAsync(autor.UsuarioId, vida, historia, default);
            Assert.NotNull(inicial);
            var publicada = new HistoriaRequest
            {
                Titulo = "Consequência compartilhada",
                Conteudo = "Texto compartilhado",
                Classificacao = 3,
                VersaoRegistro = inicial.VersaoRegistro
            };

            Assert.Equal(ResultadoGravacaoHistoria.Sucesso,
                (await repo.GravarAsync(autor.UsuarioId, vida, historia, publicada, default)).Resultado);
            Assert.Equal(ResultadoGravacaoHistoria.Conflito,
                (await repo.GravarAsync(autor.UsuarioId, vida, historia, publicada, default)).Resultado);
            Assert.Equal(ResultadoGravacaoHistoria.Proibida,
                (await repo.GravarAsync(leitor.UsuarioId, vida, historia, publicada, default)).Resultado);

            var atual = await repo.ObterAsync(leitor.UsuarioId, vida, historia, default);
            Assert.NotNull(atual);
            Assert.Equal((byte)3, atual.Classificacao);
            var versoesDoLeitor = await repo.HistoricoAsync(leitor.UsuarioId, vida, historia, 1, default);
            Assert.NotNull(versoesDoLeitor);
            Assert.Empty(versoesDoLeitor);
            var versoesDoAutor = await repo.HistoricoAsync(autor.UsuarioId, vida, historia, 1, default);
            Assert.NotNull(versoesDoAutor);
            Assert.Equal("Texto privado", Assert.Single(versoesDoAutor).Conteudo);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM vidas.HistoriasHistorico WHERE HistoriaId IN
                    (SELECT HistoriaId FROM vidas.Historias WHERE VidaId = {vida});
                DELETE FROM vidas.Historias WHERE VidaId = {vida};
                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == leitor.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == leitor.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"historias-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("HistoriasTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }

    private static ParticipanteVida Participacao(Guid vida, Guid usuario, PapelParticipanteVidaEnum papel) =>
        new()
        {
            ParticipanteId = Guid.NewGuid(),
            VidaId = vida,
            UsuarioId = usuario,
            Papel = papel,
            DataEntrada = DateTime.UtcNow
        };
}
