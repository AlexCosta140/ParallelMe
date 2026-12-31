using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.IA;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class ConversasVidaSqlIntegrationTests
{
    [Fact]
    public async Task PesquisaRespeitaConversaPrivadaESnapshotNaoRecebeMensagensPosteriores()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var convidado = CriarUsuario();
        var vida = Guid.NewGuid();
        var conversa = Guid.Empty;
        var repo = new ConversasVida(db);
        try
        {
            db.AddRange(autor, convidado, new Vida
            {
                VidaId = vida, Nome = "Vida das conversas", StatusVida = StatusVidaEnum.Ativa, DataCriacao = DateTime.UtcNow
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
            var criada = await repo.CriarAsync(autor.UsuarioId, vida, "Primeira conversa", default);
            conversa = criada.Id;
            Assert.Equal(OperacaoConversa.Sucesso, criada.Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, 1, 2, N'palavra antiga'), ({conversa}, 2, 1, N'prompt interno');
                """);
            Assert.Empty((await repo.PesquisarAsync(convidado.UsuarioId, vida, "antiga", null, null, null, 1, default))!);
            Assert.Null(await repo.MensagensAsync(convidado.UsuarioId, vida, conversa, null, 1, default));
            Assert.Null(await repo.ResumirAsync(convidado.UsuarioId, vida, conversa, null, default));
            Assert.Equal(OperacaoConversa.NaoEncontrada,
                await repo.AlterarFavoritoAsync(convidado.UsuarioId, vida, conversa, null, true, default));
            Assert.False(Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default))!).Favorita);
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarFavoritoAsync(autor.UsuarioId, vida, conversa, null, true, default));
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarFavoritoAsync(autor.UsuarioId, vida, conversa, null, true, default));
            Assert.True(Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default, somenteFavoritas: true))!).Favorita);


            var categoria = await db.Database.SqlQueryRaw<Guid>("""
                SELECT CategoriaHistoriaId AS [Value] FROM vidas.CategoriasHistoria
                WHERE VidaId IS NULL AND Nome = N'Estudos'
                """).SingleAsync();
            Assert.Equal(OperacaoConversa.NaoEncontrada,
                await repo.ClassificarAsync(convidado.UsuarioId, vida, conversa, categoria, default));
            Assert.Equal(OperacaoConversa.CategoriaInvalida,
                await repo.ClassificarAsync(autor.UsuarioId, vida, conversa, Guid.NewGuid(), default));
            Assert.Equal(OperacaoConversa.Sucesso, await repo.ClassificarAsync(autor.UsuarioId, vida, conversa, categoria, default));
            var copia = await repo.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = 2, Destinatarios = [convidado.UsuarioId] }, default);
            Assert.Equal(OperacaoConversa.Sucesso, copia.Resultado);
            Assert.Equal(OperacaoConversa.Sucesso, await repo.ClassificarAsync(autor.UsuarioId, vida, conversa, null, default));
            var copiaFiltrada = Assert.Single((await repo.PesquisarAsync(
                convidado.UsuarioId, vida, "antiga", categoria, null, null, 1, default))!);
            Assert.Empty((await repo.PesquisarAsync(convidado.UsuarioId, vida, "antiga", categoria, null, null,
                1, default, "historia"))!);
            Assert.Empty((await repo.PesquisarAsync(convidado.UsuarioId, vida, "antiga", categoria, null, null,
                1, default, "memoria"))!);
            Assert.Equal(copiaFiltrada, Assert.Single((await repo.PesquisarAsync(convidado.UsuarioId, vida,
                "antiga", categoria, null, null, 1, default, "conversa"))!));
            Assert.Equal(new ResumoPesquisaVida(0, 0, 1),
                await repo.ResumirPesquisaAsync(convidado.UsuarioId, vida, "antiga", categoria, null, null, default));
            Assert.Null(await repo.ResumirPesquisaAsync(convidado.UsuarioId, Guid.NewGuid(), "antiga", categoria, null, null, default));
            Assert.Equal(copia.Id, copiaFiltrada.CompartilhamentoId);
            Assert.Equal(categoria, copiaFiltrada.CategoriaId);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, 3, 3, N'palavra posterior');
                """);
            Assert.Equal("palavra antiga", Assert.Single((await repo.MensagensAsync(
                convidado.UsuarioId, vida, conversa, copia.Id, 1, default))!).Conteudo);
            Assert.Empty((await repo.PesquisarAsync(convidado.UsuarioId, vida, "posterior", null, null, null, 1, default))!);
            Assert.Empty((await repo.PesquisarAsync(autor.UsuarioId, vida, "prompt interno", null, null, null, 1, default))!);
            Assert.Single((await repo.PesquisarAsync(convidado.UsuarioId, vida, "antiga", null, null, null, 1, default))!);

            var continua = await repo.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = 1, Destinatarios = [] }, default);
            Assert.Equal(2, (await repo.MensagensAsync(convidado.UsuarioId, vida, conversa, continua.Id, 1, default))!.Count);
            Assert.Empty((await repo.ListarAsync(convidado.UsuarioId, vida, 1, default, somenteFavoritas: true))!);
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarFavoritoAsync(convidado.UsuarioId, vida, conversa, continua.Id, true, default));
            Assert.Equal(continua.Id, Assert.Single(
                (await repo.ListarAsync(convidado.UsuarioId, vida, 1, default, somenteFavoritas: true))!).CompartilhamentoId);
            Assert.False(Assert.Single((await repo.ListarAsync(convidado.UsuarioId, vida, 1, default))!,
                c => c.CompartilhamentoId == copia.Id).Favorita);

            var pastaAutor = await repo.GravarPastaAsync(autor.UsuarioId, vida, null, "Arquivo pessoal", default);
            Assert.Equal(OperacaoConversa.Sucesso, pastaAutor.Resultado);
            Assert.Equal(OperacaoConversa.NomePastaEmUso,
                (await repo.GravarPastaAsync(autor.UsuarioId, vida, null, " Arquivo pessoal ", default)).Resultado);
            Assert.Empty((await repo.ListarPastasAsync(convidado.UsuarioId, vida, 1, default))!);
            Assert.Equal(OperacaoConversa.NaoEncontrada,
                await repo.MoverParaPastaAsync(convidado.UsuarioId, vida, conversa, continua.Id, pastaAutor.Id, default));

            var pastaConvidado = await repo.GravarPastaAsync(convidado.UsuarioId, vida, null, "Arquivo pessoal", default);
            Assert.Equal(OperacaoConversa.Sucesso, pastaConvidado.Resultado);
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.MoverParaPastaAsync(convidado.UsuarioId, vida, conversa, continua.Id, pastaConvidado.Id, default));
            Assert.Equal(continua.Id, Assert.Single(
                (await repo.ListarAsync(convidado.UsuarioId, vida, 1, default, pasta: pastaConvidado.Id))!).CompartilhamentoId);
            Assert.Null(await repo.ListarAsync(autor.UsuarioId, vida, 1, default, pasta: pastaConvidado.Id));
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.MoverParaPastaAsync(convidado.UsuarioId, vida, conversa, continua.Id, null, default));
            Assert.Empty((await repo.ListarAsync(convidado.UsuarioId, vida, 1, default, pasta: pastaConvidado.Id))!);
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.MoverParaPastaAsync(convidado.UsuarioId, vida, conversa, continua.Id, pastaConvidado.Id, default));
            Assert.Equal(OperacaoConversa.Sucesso,
                (await repo.GravarPastaAsync(autor.UsuarioId, vida, pastaAutor.Id, "Ideias", default)).Resultado);
            Assert.Equal("Ideias", Assert.Single((await repo.ListarPastasAsync(autor.UsuarioId, vida, 1, default))!).Nome);
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.MoverParaPastaAsync(autor.UsuarioId, vida, conversa, null, pastaAutor.Id, default));
            Assert.Equal(OperacaoConversa.Sucesso, await repo.ExcluirPastaAsync(autor.UsuarioId, vida, pastaAutor.Id, default));
            Assert.Null(Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default))!,
                c => c.CompartilhamentoId is null).PastaId);

            var resumoCopia = await repo.ResumirAsync(convidado.UsuarioId, vida, conversa, copia.Id, default);
            Assert.Equal("palavra antiga", Assert.Single(resumoCopia!.Trechos).Conteudo);
            var resumoContinuo = await repo.ResumirAsync(convidado.UsuarioId, vida, conversa, continua.Id, default);
            Assert.Equal(new[] { "palavra antiga", "palavra posterior" }, resumoContinuo!.Trechos.Select(t => t.Conteudo));

            await repo.RevogarAsync(autor.UsuarioId, vida, conversa, continua.Id, default);
            Assert.Null(await repo.ResumirAsync(convidado.UsuarioId, vida, conversa, continua.Id, default));
            Assert.Empty((await repo.ListarAsync(convidado.UsuarioId, vida, 1, default, pasta: pastaConvidado.Id))!);
            Assert.Empty((await repo.ListarAsync(convidado.UsuarioId, vida, 1, default, somenteFavoritas: true))!);
            Assert.Equal(OperacaoConversa.NaoEncontrada,
                await repo.AlterarFavoritoAsync(convidado.UsuarioId, vida, conversa, continua.Id, true, default));

            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarFavoritoAsync(autor.UsuarioId, vida, conversa, null, false, default));
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarFavoritoAsync(autor.UsuarioId, vida, conversa, null, false, default));
            Assert.Empty((await repo.ListarAsync(autor.UsuarioId, vida, 1, default, somenteFavoritas: true))!);
            Assert.Empty((await repo.PesquisarAsync(convidado.UsuarioId, vida, "posterior", null, null, null, 1, default))!);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM ia.ConversaCompartilhamentoMensagens WHERE CompartilhamentoId IN
                    (SELECT CompartilhamentoId FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa});
                DELETE FROM ia.ConversaCompartilhamentoDestinatarios WHERE CompartilhamentoId IN
                    (SELECT CompartilhamentoId FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa});
                DELETE FROM ia.ConversaCompartilhamentos WHERE ConversaId = {conversa};
                DELETE FROM ia.Mensagens WHERE ConversaId = {conversa};
                DELETE FROM ia.Conversas WHERE ConversaId = {conversa};

                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"conversas-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("ConversasTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }
}
