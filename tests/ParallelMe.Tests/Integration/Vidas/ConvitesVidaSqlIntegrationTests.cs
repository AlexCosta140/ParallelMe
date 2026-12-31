using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Vidas;

public sealed class ConvitesVidaSqlIntegrationTests
{
    [Fact]
    public async Task ConviteVinculaTokenAoEmailESoAtivaParticipacaoUmaVez()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var autor = CriarUsuario();
        var convidado = CriarUsuario();
        var vida = Guid.NewGuid();
        var conviteId = Guid.Empty;
        var chave = RandomNumberGenerator.GetBytes(32);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConfirmacaoEmail:ChaveOutbox"] = Convert.ToBase64String(chave)
        }).Build();
        var parametros = new ParametroSistemaService(new ParametroSistemaRepository(db));
        var repo = new ConviteVidaRepository(db, parametros, new ConfirmacaoEmail(db, parametros, config));
        try
        {
            db.AddRange(autor, convidado, new Vida
            {
                VidaId = vida, Nome = "Vida do convite", StatusVida = StatusVidaEnum.Ativa, DataCriacao = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.Add(new ParticipanteVida
            {
                ParticipanteId = Guid.NewGuid(), VidaId = vida, UsuarioId = autor.UsuarioId,
                Papel = PapelParticipanteVidaEnum.Proprietario, DataEntrada = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var dados = new CriarConviteRequest { Email = convidado.Email, Papel = (byte)PapelParticipanteVidaEnum.Editor };
            Assert.Equal(StatusOperacaoConvite.NaoEncontrado, (await repo.CriarAsync(convidado.UsuarioId, vida, dados, default)).Status);
            var resultado = await repo.CriarAsync(autor.UsuarioId, vida, dados, default);
            conviteId = resultado.Id;
            Assert.Equal(StatusOperacaoConvite.Sucesso, resultado.Status);
            db.ChangeTracker.Clear();

            Assert.Equal(StatusOperacaoConvite.Aguarde, (await repo.CriarAsync(autor.UsuarioId, vida, dados, default)).Status);
            Assert.Single((await repo.ListarAsync(autor.UsuarioId, vida, 1, default))!);
            Assert.Null(await repo.ListarAsync(convidado.UsuarioId, vida, 1, default));

            var envelope = await db.Database.SqlQuery<byte[]>($"""
                SELECT CorpoCifrado AS [Value] FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {conviteId}
                """).SingleAsync();
            var texto = new byte[envelope.Length - 28];
            using var aes = new AesGcm(chave, 16);
            aes.Decrypt(envelope.AsSpan(0, 12), envelope.AsSpan(28), envelope.AsSpan(12, 16), texto,
                Encoding.UTF8.GetBytes($"{conviteId:N}:corpo"));
            var token = Regex.Match(Encoding.UTF8.GetString(texto), "[A-F0-9]{64}").Value;
            Assert.Equal(StatusOperacaoConvite.NaoEncontrado, await repo.ResponderAsync(autor.UsuarioId, token, true, default));
            Assert.Equal(StatusOperacaoConvite.Sucesso, await repo.ResponderAsync(convidado.UsuarioId, token, true, default));
            db.ChangeTracker.Clear();
            Assert.Equal(StatusOperacaoConvite.NaoEncontrado, await repo.ResponderAsync(convidado.UsuarioId, token, true, default));
            var participacao = await db.ParticipantesVida.AsNoTracking().SingleAsync(p => p.VidaId == vida &&
                p.UsuarioId == convidado.UsuarioId);
            Assert.Equal(PapelParticipanteVidaEnum.Editor, participacao.Papel);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {conviteId};
                DELETE FROM vidas.ParticipantesHistorico WHERE VidaId = {vida};
                DELETE FROM vidas.Convites WHERE VidaId = {vida};
                """);
            await db.ParticipantesVida.Where(p => p.VidaId == vida).ExecuteDeleteAsync();
            await db.Vidas.Where(v => v.VidaId == vida).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == autor.UsuarioId || c.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == autor.UsuarioId || u.UsuarioId == convidado.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private static Usuario CriarUsuario()
    {
        var email = $"convite-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("ConviteTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);
        usuario.ConfirmarEmail();
        return usuario;
    }
}
