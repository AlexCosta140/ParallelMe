using Microsoft.EntityFrameworkCore;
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
            Assert.Equal(ParallelMe.Application.DTOs.IA.OperacaoConversa.Sucesso, criada.Resultado);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({conversa}, 1, 2, N'palavra antiga'), ({conversa}, 2, 1, N'prompt interno');
                """);
            Assert.Empty((await repo.PesquisarAsync(convidado.UsuarioId, vida, "antiga", null, null, null, 1, default))!);
            Assert.Null(await repo.MensagensAsync(convidado.UsuarioId, vida, conversa, null, 1, default));

            var copia = await repo.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = 2, Destinatarios = [convidado.UsuarioId] }, default);
            Assert.Equal(ParallelMe.Application.DTOs.IA.OperacaoConversa.Sucesso, copia.Resultado);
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
            await repo.RevogarAsync(autor.UsuarioId, vida, conversa, continua.Id, default);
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
