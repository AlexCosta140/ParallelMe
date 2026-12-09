using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class MemoriasSqlIntegrationTests
{
    [Fact]
    public async Task ProtegeMemoriasPrivadasEVersoesAnterioresERejeitaEdicaoObsoleta()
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
                Nome = "Teste de memórias",
                StatusVida = StatusVidaEnum.Ativa,
                DataCriacao = DateTime.UtcNow
            });
            await db.SaveChangesAsync();

            db.AddRange(Participacao(vida, autor.UsuarioId, PapelParticipanteVidaEnum.Proprietario),
                Participacao(vida, leitor.UsuarioId, PapelParticipanteVidaEnum.Leitor));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var repo = new MemoriaRepository(db);
            var (resultado, memoria) = await repo.GravarAsync(autor.UsuarioId, vida, null,
                new() { Titulo = "Relato privado", Conteudo = "Texto privado", Classificacao = 1, Privada = true },
                default);
            Assert.Equal(ResultadoGravacaoMemoria.Sucesso, resultado);
            Assert.Null(await repo.ObterAsync(leitor.UsuarioId, vida, memoria, default));
            Assert.Null(await repo.HistoricoAsync(leitor.UsuarioId, vida, memoria, 1, default));
            var encontradas = await repo.ListarAsync(leitor.UsuarioId, vida,
                new("privado", null, null, null, 2), 1, default);
            Assert.NotNull(encontradas);
            Assert.Empty(encontradas);
            Assert.Null(await repo.ObterAsync(autor.UsuarioId, Guid.NewGuid(), memoria, default));

            var inicial = await repo.ObterAsync(autor.UsuarioId, vida, memoria, default);
            Assert.NotNull(inicial);
            var publicada = new MemoriaRequest
            {
                Titulo = "Consequência compartilhada",
                Conteudo = "Texto compartilhado",
                Classificacao = 3,
                Importancia = 1,
                VersaoRegistro = inicial.VersaoRegistro
            };

            Assert.Equal(ResultadoGravacaoMemoria.Sucesso,
                (await repo.GravarAsync(autor.UsuarioId, vida, memoria, publicada, default)).Resultado);
            Assert.Equal(ResultadoGravacaoMemoria.Conflito,
                (await repo.GravarAsync(autor.UsuarioId, vida, memoria, publicada, default)).Resultado);
            Assert.Equal(ResultadoGravacaoMemoria.Proibida,
                (await repo.GravarAsync(leitor.UsuarioId, vida, memoria, publicada, default)).Resultado);

            var atual = await repo.ObterAsync(leitor.UsuarioId, vida, memoria, default);
            Assert.NotNull(atual);
            Assert.Equal((byte)3, atual.Classificacao);
            Assert.Equal((byte)1, atual.Importancia);
            Assert.Equal((byte)1, atual.Origem);
            var versoesDoLeitor = await repo.HistoricoAsync(leitor.UsuarioId, vida, memoria, 1, default);
            Assert.NotNull(versoesDoLeitor);
            Assert.Empty(versoesDoLeitor);
            var versoesDoAutor = await repo.HistoricoAsync(autor.UsuarioId, vida, memoria, 1, default);
            Assert.NotNull(versoesDoAutor);
            Assert.Equal("Texto privado", Assert.Single(versoesDoAutor).Conteudo);

            var sugestao = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT memorias.SugestoesMemoria
                    (SugestaoMemoriaId, VidaId, UsuarioDestinatarioId, TituloSugerido, ConteudoSugerido)
                VALUES ({sugestao}, {vida}, {autor.UsuarioId}, N'Sugestão', N'Sugestão privada');
                """);
            Assert.Single((await repo.ListarSugestoesAsync(autor.UsuarioId, vida, 1, default))!);
            Assert.Empty((await repo.ListarSugestoesAsync(leitor.UsuarioId, vida, 1, default))!);
            var decisao = new DecisaoSugestaoMemoriaRequest { Aprovar = true, Classificacao = 4 };
            Assert.Equal(ResultadoGravacaoMemoria.NaoEncontrada,
                (await repo.DecidirSugestaoAsync(leitor.UsuarioId, vida, sugestao, decisao, default)).Resultado);
            var aprovada = await repo.DecidirSugestaoAsync(autor.UsuarioId, vida, sugestao, decisao, default);
            Assert.Equal(ResultadoGravacaoMemoria.Sucesso, aprovada.Resultado);
            Assert.Equal(ResultadoGravacaoMemoria.NaoEncontrada,
                (await repo.DecidirSugestaoAsync(autor.UsuarioId, vida, sugestao, decisao, default)).Resultado);
            Assert.Null(await repo.ObterAsync(leitor.UsuarioId, vida, aprovada.Id, default));
            Assert.Equal((byte)2, (await repo.ObterAsync(autor.UsuarioId, vida, aprovada.Id, default))?.Origem);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM memorias.SugestoesMemoria WHERE VidaId = {vida};
                DELETE FROM memorias.MemoriaHistorico WHERE MemoriaId IN
                    (SELECT MemoriaId FROM memorias.Memorias WHERE VidaId = {vida});
                DELETE FROM memorias.Memorias WHERE VidaId = {vida};
                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == leitor.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == leitor.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"memorias-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("MemoriasTeste123!abc");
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
