using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Assinaturas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class TransferenciasVidaSqlIntegrationTests
{
    [Fact]
    public async Task TransferenciaExigeAceiteECapacidadeEPreservaParticipacao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var convidado = CriarUsuario();
        var vida = Guid.NewGuid();
        var parametros = new ParametroSistemaService(new ParametroSistemaRepository(db));
        var repo = new TransferenciaVidaRepository(db, new CalculadorCapacidadeVida(db), parametros);
        try
        {
            db.AddRange(autor, convidado, new Vida
            {
                VidaId = vida, Nome = "Vida da transferência", StatusVida = StatusVidaEnum.Ativa, DataCriacao = DateTime.UtcNow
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

            var dados = new SolicitarTransferenciaRequest
            {
                DestinatarioId = convidado.UsuarioId,
                DestinoProprietarioAtual = (byte)DestinoProprietarioTransferenciaEnum.PermanecerEditor
            };
            var (resultado, id) = await repo.SolicitarAsync(autor.UsuarioId, vida, dados, default);
            Assert.Equal(ResultadoTransferencia.Sucesso, resultado);
            db.ChangeTracker.Clear();
            Assert.Equal(ResultadoTransferencia.NaoEncontrada, await repo.ResponderAsync(autor.UsuarioId, vida, id, true, default));
            Assert.Equal(ResultadoTransferencia.SemCapacidade, await repo.ResponderAsync(convidado.UsuarioId, vida, id, true, default));
            db.ChangeTracker.Clear();

            var plano = await db.Planos.AsNoTracking().SingleAsync(p => p.CodigoPlano == "A");
            var agora = DateTime.UtcNow;
            db.Assinaturas.Add(new Assinatura
            {
                AssinaturaId = Guid.NewGuid(), UsuarioId = convidado.UsuarioId, PlanoId = plano.PlanoId,
                StatusAssinatura = "ATIVA", DataContratacao = agora, DataCriacao = agora,
                DataInicioVigencia = agora.AddDays(-1), DataFimPeriodoAtual = agora.AddDays(30)
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            Assert.Equal(ResultadoTransferencia.Sucesso, await repo.ResponderAsync(convidado.UsuarioId, vida, id, true, default));
            db.ChangeTracker.Clear();
            Assert.Equal(ResultadoTransferencia.NaoEncontrada, await repo.ResponderAsync(convidado.UsuarioId, vida, id, true, default));
            var participantes = await db.ParticipantesVida.AsNoTracking().Where(p => p.VidaId == vida).ToListAsync();
            Assert.Equal(convidado.UsuarioId, Assert.Single(participantes, p => p.Papel == PapelParticipanteVidaEnum.Proprietario).UsuarioId);
            Assert.Equal(autor.UsuarioId, Assert.Single(participantes, p => p.Papel == PapelParticipanteVidaEnum.Editor).UsuarioId);
            Assert.Single(await db.ParticipantesVidaHistorico.AsNoTracking().Where(h => h.VidaId == vida &&
                h.TipoEvento == TipoEventoParticipanteVidaEnum.PropriedadeTransferida).ToListAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM vidas.ParticipantesHistorico WHERE VidaId = {vida};
                DELETE FROM vidas.TransferenciasPropriedade WHERE VidaId = {vida};
                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Assinaturas.Where(a => a.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"transferencia-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("TransferenciaTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }
}
