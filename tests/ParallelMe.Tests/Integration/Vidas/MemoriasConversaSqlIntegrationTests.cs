using ParallelMe.Application.DTOs.IA;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class MemoriasConversaSqlIntegrationTests
{
    [Fact]
    public async Task BloqueioEProvenienciaRespeitamAutorVisibilidadeECopia()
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
                VidaId = vida, Nome = "Vida das memórias usadas", StatusVida = StatusVidaEnum.Ativa, DataCriacao = DateTime.UtcNow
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
            var criada = await repo.CriarAsync(autor.UsuarioId, vida, "Memórias", default);
            Assert.Equal(OperacaoConversa.Sucesso, criada.Resultado);
            conversa = criada.Id;
            var resposta = Guid.NewGuid();
            var outraResposta = Guid.NewGuid();
            var publica = Guid.NewGuid();
            var privada = Guid.NewGuid();
            var legado = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT memorias.Memorias (MemoriaId, VidaId, CriadoPorUsuarioId, Titulo, Conteudo, Visibilidade)
                VALUES ({publica}, {vida}, {autor.UsuarioId}, N'Hoje pública', N'Conteúdo', 1),
                    ({privada}, {vida}, {autor.UsuarioId}, N'Hoje privada', N'Conteúdo', 2),
                    ({legado}, {vida}, {autor.UsuarioId}, N'Origem incerta', N'Conteúdo', 1);
                INSERT ia.Mensagens (MensagemId, ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({resposta}, {conversa}, 1, 3, N'Resposta');
                INSERT ia.MemoriasUtilizadasMensagem
                    (MensagemId, MemoriaId, TituloMemoriaUtilizada, VersaoMemoriaUtilizada, VisibilidadeUtilizada)
                VALUES ({resposta}, {publica}, N'Título público original', 1, 1),
                       ({resposta}, {privada}, N'Título privado original', 1, 2),
                       ({resposta}, {legado}, N'Título sem evidência', NULL, NULL);
                """);

            Assert.Equal(3, (await repo.MemoriasUtilizadasAsync(autor.UsuarioId, vida, conversa, resposta, null, 1, default))!.Count);
            Assert.Null(await repo.MemoriasUtilizadasAsync(convidado.UsuarioId, vida, conversa, resposta, null, 1, default));

            var copia = await repo.CompartilharAsync(autor.UsuarioId, vida, conversa,
                new() { Modo = 2, Destinatarios = [convidado.UsuarioId] }, default);
            Assert.Equal(OperacaoConversa.Sucesso, copia.Resultado);
            var rastro = await repo.MemoriasUtilizadasAsync(convidado.UsuarioId, vida, conversa, resposta, copia.Id, 1, default);
            Assert.Equal("Título público original", Assert.Single(rastro!).TituloMemoriaUtilizada);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT ia.Mensagens (MensagemId, ConversaId, NumeroSequencial, Papel, Conteudo)
                VALUES ({outraResposta}, {conversa}, 2, 3, N'Resposta posterior');
                """);
            Assert.Null(await repo.MemoriasUtilizadasAsync(convidado.UsuarioId, vida, conversa, outraResposta, copia.Id, 1, default));
            Assert.Equal(OperacaoConversa.NaoEncontrada,
                await repo.AlterarBloqueioMemoriaAsync(convidado.UsuarioId, vida, conversa, publica, true, default));
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarBloqueioMemoriaAsync(autor.UsuarioId, vida, conversa, publica, true, default));
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarBloqueioMemoriaAsync(autor.UsuarioId, vida, conversa, publica, true, default));
            Assert.Equal(publica, Assert.Single((await repo.MemoriasBloqueadasAsync(autor.UsuarioId, vida, conversa, 1, default))!).MemoriaId);
            Assert.Null(await repo.MemoriasBloqueadasAsync(convidado.UsuarioId, vida, conversa, 1, default));
            Assert.DoesNotContain((await repo.MemoriasDisponiveisAsync(autor.UsuarioId, vida, conversa, 1, default))!,
                m => m.MemoriaId == publica);
            Assert.Equal(OperacaoConversa.Sucesso,
                await repo.AlterarBloqueioMemoriaAsync(autor.UsuarioId, vida, conversa, publica, false, default));
            Assert.Empty((await repo.MemoriasBloqueadasAsync(autor.UsuarioId, vida, conversa, 1, default))!);
            Assert.Contains((await repo.MemoriasDisponiveisAsync(autor.UsuarioId, vida, conversa, 1, default))!,
                m => m.MemoriaId == publica);
            Assert.Equal("Título público original", Assert.Single((await repo.MemoriasUtilizadasAsync(
                convidado.UsuarioId, vida, conversa, resposta, copia.Id, 1, default))!).TituloMemoriaUtilizada);
            await repo.RevogarAsync(autor.UsuarioId, vida, conversa, copia.Id, default);
            Assert.Null(await repo.MemoriasUtilizadasAsync(convidado.UsuarioId, vida, conversa, resposta, copia.Id, 1, default));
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
                DELETE FROM ia.MemoriasExcluidasConversa WHERE ConversaId = {conversa};
                DELETE FROM ia.MemoriasUtilizadasMensagem WHERE MensagemId IN
                    (SELECT MensagemId FROM ia.Mensagens WHERE ConversaId = {conversa});
                DELETE FROM ia.Mensagens WHERE ConversaId = {conversa};
                DELETE FROM memorias.Memorias WHERE VidaId = {vida};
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
        var email = $"contextomemorias-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("ContextoMemoriasTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }
}
