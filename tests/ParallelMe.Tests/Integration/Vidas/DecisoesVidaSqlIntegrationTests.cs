using ParallelMe.Application.DTOs.Vidas;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class DecisoesVidaSqlIntegrationTests
{
    [Fact]
    public async Task PreservaAlternativasEIsolaMissoesComControleDeVersao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var convidado = CriarUsuario();
        var vida = Guid.NewGuid();
        var repo = new DecisoesVida(db);
        try
        {
            db.AddRange(autor, convidado, new Vida
            {
                VidaId = vida, Nome = "Vida das decisões", StatusVida = StatusVidaEnum.Ativa, DataCriacao = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.Add(new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = autor.UsuarioId,
                Papel = PapelParticipanteVidaEnum.Proprietario, DataEntrada = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            db.Add(new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = convidado.UsuarioId,
                Papel = PapelParticipanteVidaEnum.Leitor, DataEntrada = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var (resultado, bifurcacao) = await repo.CriarBifurcacaoAsync(autor.UsuarioId, vida,
                new() { Titulo = "Mudança", Decisao = "Simular morar em outra cidade" }, default);
            Assert.Equal(ResultadoDecisao.Sucesso, resultado);
            Assert.Equal((byte)2, (await repo.ObterBifurcacaoAsync(autor.UsuarioId, vida, bifurcacao, default))?.Classificacao);
            Assert.Null(await repo.ObterBifurcacaoAsync(convidado.UsuarioId, vida, bifurcacao, default));
            Assert.Empty((await repo.ListarBifurcacoesAsync(convidado.UsuarioId, vida, 1, default))!);
            Assert.Null(await repo.ListarAlternativasAsync(autor.UsuarioId, Guid.NewGuid(), bifurcacao, 1, default));

            var primeira = await repo.AdicionarAlternativaAsync(autor.UsuarioId, vida, bifurcacao,
                new() { Titulo = "Primeira possibilidade", Consequencia = "Hipótese de redução de custos", Classificacao = 3 }, default);
            var segunda = await repo.AdicionarAlternativaAsync(autor.UsuarioId, vida, bifurcacao,
                new() { Titulo = "Segunda possibilidade", Consequencia = "Estimativa de adaptação", Classificacao = 4 }, default);
            Assert.Equal(ResultadoDecisao.Sucesso, primeira.Resultado);
            Assert.Equal(ResultadoDecisao.Sucesso, segunda.Resultado);
            var alternativas = await repo.ListarAlternativasAsync(autor.UsuarioId, vida, bifurcacao, 1, default);
            Assert.Equal(2, alternativas!.Count);
            Assert.Contains(alternativas, a => a.AlternativaId == primeira.Id && a.Classificacao == 3);
            Assert.Contains(alternativas, a => a.AlternativaId == segunda.Id && a.Classificacao == 4);

            var acao = new MissaoRequest
            {
                Titulo = "Pesquisar preços", AcaoPlanejada = "Comparar três orçamentos",
                AlternativaOrigemId = primeira.Id, Prazo = new DateOnly(2027, 1, 15)
            };
            Assert.Equal(ResultadoDecisao.NaoEncontrado, (await repo.CriarMissaoAsync(convidado.UsuarioId, acao, default)).Resultado);
            var missao = await repo.CriarMissaoAsync(autor.UsuarioId, acao, default);
            Assert.Equal(ResultadoDecisao.Sucesso, missao.Resultado);
            Assert.Null(await repo.ObterMissaoAsync(convidado.UsuarioId, missao.Id, default));
            var inicial = Assert.Single(await repo.ListarMissoesAsync(autor.UsuarioId, 1, 1, default));
            Assert.Equal(primeira.Id, inicial.AlternativaOrigemId);
            Assert.Equal(acao.Prazo, inicial.Prazo);
            Assert.Equal(ResultadoDecisao.Sucesso, await repo.AlterarStatusMissaoAsync(autor.UsuarioId, missao.Id,
                new() { StatusMissao = 3, VersaoRegistro = inicial.VersaoRegistro }, default));
            Assert.Equal(ResultadoDecisao.Conflito, await repo.AlterarStatusMissaoAsync(autor.UsuarioId, missao.Id,
                new() { StatusMissao = 4, VersaoRegistro = inicial.VersaoRegistro }, default));
            var final = Assert.Single(await repo.ListarMissoesAsync(autor.UsuarioId, 3, 1, default));
            Assert.NotNull(final.DataConclusao);
            Assert.Equal(ResultadoDecisao.TransicaoInvalida, await repo.AlterarStatusMissaoAsync(autor.UsuarioId, missao.Id,
                new() { StatusMissao = 1, VersaoRegistro = final.VersaoRegistro }, default));
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM usuarios.MissoesReais WHERE UsuarioId = {autor.UsuarioId} OR UsuarioId = {convidado.UsuarioId};
                DELETE FROM vidas.AlternativasBifurcacao WHERE BifurcacaoId IN
                    (SELECT BifurcacaoId FROM vidas.Bifurcacoes WHERE VidaId = {vida});
                DELETE FROM vidas.Bifurcacoes WHERE VidaId = {vida};
                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"decisoes-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("DecisoesTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }
}
