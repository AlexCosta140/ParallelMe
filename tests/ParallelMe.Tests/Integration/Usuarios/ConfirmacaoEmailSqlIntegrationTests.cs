using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Usuarios;

public sealed class ConfirmacaoEmailSqlIntegrationTests
{
    [Fact]
    public async Task RecuperacaoConsomeTokenEEncerraSessoesNaMesmaTransacao()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var chave = RandomNumberGenerator.GetBytes(32);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConfirmacaoEmail:ChaveOutbox"] = Convert.ToBase64String(chave),
            ["RecuperacaoSenha:ChaveHmac"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();
        var parametros = new ParametroSistemaService(new ParametroSistemaRepository(db));
        var autenticacao = new AutenticacaoRepository(db);
        var configuracoes = new ConfiguracoesSeguranca(parametros);
        var hasher = new PasswordHasher();
        var historico = new HistoricoSenhaService(new HistoricoSenhaRepository(db), hasher,
            new PoliticaSenhaService(new SenhaNaoComprometida(), configuracoes), configuracoes);
        var recuperacao = new RecuperacaoSenha(db, configuracoes, new ConfirmacaoEmail(db, parametros, config),
            historico, autenticacao);
        var email = $"recuperacao-{Guid.NewGuid():N}@parallelme.local";
        var anterior = hasher.GerarHash("SenhaAnterior123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            anterior.PasswordHash, anterior.AlgoritmoHash, anterior.ParametrosHash);
        usuario.ConfirmarEmail();

        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var sessao = Sessao.Criar(usuario.UsuarioId, null, null, null, agora.AddMinutes(30));
            await autenticacao.CriarSessaoAsync(sessao,
                TokenAtualizacao.Criar(sessao.SessaoId, RandomNumberGenerator.GetBytes(32), agora.AddMinutes(30)));
            db.ChangeTracker.Clear();

            await recuperacao.SolicitarAsync(email, "192.0.2.1", default);
            var id = await db.Database.SqlQuery<Guid>($"""
                SELECT EmailOutboxId AS [Value] FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario.UsuarioId}
                """).SingleAsync();
            var bytes = await db.Database.SqlQuery<byte[]>($"""
                SELECT CorpoCifrado AS [Value] FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {id}
                """).SingleAsync();
            var texto = new byte[bytes.Length - 28];
            using var aes = new AesGcm(chave, 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), texto,
                Encoding.UTF8.GetBytes($"{id:N}:corpo"));
            var token = Regex.Match(Encoding.UTF8.GetString(texto), "[A-F0-9]{64}").Value;

            const string nova = "NovaSenhaRecuperada745!abc";
            Assert.True(await recuperacao.RedefinirAsync(token, nova, default));
            Assert.False(await recuperacao.RedefinirAsync(token, nova, default));
            Assert.Null(await autenticacao.ObterSessaoAtivaPorIdAsync(sessao.SessaoId));
            var atualizado = await db.Credenciais.AsNoTracking().SingleAsync(c => c.UsuarioId == usuario.UsuarioId);
            Assert.True(hasher.VerificarSenha(nova, atualizado.PasswordHash, atualizado.AlgoritmoHash, atualizado.ParametrosHash));
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM notificacoes.Notificacoes WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM seguranca.TokensRecuperacaoSenha WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM seguranca.SolicitacoesRecuperacaoSenha WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM seguranca.TokensAtualizacao WHERE SessaoId IN
                    (SELECT SessaoId FROM seguranca.Sessoes WHERE UsuarioId = {usuario.UsuarioId});
                DELETE FROM seguranca.Sessoes WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM usuarios.HistoricoSenhas WHERE UsuarioId = {usuario.UsuarioId};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task AlteracaoEmailConfirmaNovoEnderecoERevogaSessoes()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var chave = RandomNumberGenerator.GetBytes(32);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConfirmacaoEmail:ChaveHmac"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["ConfirmacaoEmail:ChaveOutbox"] = Convert.ToBase64String(chave),
            ["RecuperacaoSenha:ChaveHmac"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }).Build();

        const string senha = "SenhaAtual123!abc";
        var hasher = new PasswordHasher();
        var hash = hasher.GerarHash(senha);
        var antigo = $"antigo-{Guid.NewGuid():N}@parallelme.local";
        var novo = $"novo-{Guid.NewGuid():N}@parallelme.local";
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", antigo, antigo.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            hash.PasswordHash, hash.AlgoritmoHash, hash.ParametrosHash);
        usuario.ConfirmarEmail();

        var autenticacao = new AutenticacaoRepository(db);
        var parametros = new ParametroSistemaService(new ParametroSistemaRepository(db));
        var confirmacao = new ConfirmacaoEmail(db, parametros, config);
        var configuracoes = new ConfiguracoesSeguranca(parametros);
        var historico = new HistoricoSenhaService(new HistoricoSenhaRepository(db), hasher,
            new PoliticaSenhaService(new SenhaNaoComprometida(), configuracoes), configuracoes);
        var recuperacao = new RecuperacaoSenha(db, configuracoes, confirmacao, historico, autenticacao);
        var alteracao = new AlteracaoEmail(db, confirmacao, hasher, autenticacao);

        try
        {
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var sessao = Sessao.Criar(usuario.UsuarioId, null, null, null, agora.AddMinutes(30));
            await autenticacao.CriarSessaoAsync(sessao,
                TokenAtualizacao.Criar(sessao.SessaoId, RandomNumberGenerator.GetBytes(32), agora.AddMinutes(30)));
            db.ChangeTracker.Clear();

            await recuperacao.SolicitarAsync(antigo, "192.0.2.41", default);
            Assert.False(await alteracao.SolicitarAsync(usuario.UsuarioId, sessao.SessaoId, novo, "incorreta", default));
            Assert.True(await alteracao.SolicitarAsync(usuario.UsuarioId, sessao.SessaoId, novo, senha, default));
            Assert.True(await alteracao.SolicitarAsync(usuario.UsuarioId, sessao.SessaoId,
                $"outro-{Guid.NewGuid():N}@parallelme.local", senha, default));
            Assert.Equal(antigo, (await db.Usuarios.AsNoTracking().SingleAsync(u => u.UsuarioId == usuario.UsuarioId)).Email);

            var id = await db.Database.SqlQuery<Guid>($"""
                SELECT EmailOutboxId AS [Value] FROM notificacoes.EmailOutbox
                WHERE UsuarioId = {usuario.UsuarioId} AND TipoMensagem = 'CONFIRMACAO_ALTERACAO_EMAIL'
                """).SingleAsync();
            var bytes = await db.Database.SqlQuery<byte[]>($"""
                SELECT CorpoCifrado AS [Value] FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {id}
                """).SingleAsync();
            var texto = new byte[bytes.Length - 28];
            using var aes = new AesGcm(chave, 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), texto,
                Encoding.UTF8.GetBytes($"{id:N}:corpo"));
            var codigo = Regex.Match(Encoding.UTF8.GetString(texto), "[0-9]{6}").Value;

            Assert.False(await confirmacao.ConfirmarAsync(novo, codigo, default));
            Assert.Null(await alteracao.ConfirmarAsync(usuario.UsuarioId, sessao.SessaoId, novo, "incorreta", codigo, default));
            Assert.False(await alteracao.ConfirmarAsync(usuario.UsuarioId, sessao.SessaoId,
                $"outro-{Guid.NewGuid():N}@parallelme.local", senha, codigo, default));
            Assert.True(await alteracao.ConfirmarAsync(usuario.UsuarioId, sessao.SessaoId, novo, senha, codigo, default));
            Assert.Null(await autenticacao.ObterSessaoAtivaPorIdAsync(sessao.SessaoId));
            Assert.Equal("ALTERACAO_EMAIL", await db.Database.SqlQuery<string>($"""
                SELECT MotivoRevogacao AS [Value] FROM seguranca.TokensRecuperacaoSenha
                WHERE UsuarioId = {usuario.UsuarioId}
                """).SingleAsync());
            var atualizado = await db.Usuarios.AsNoTracking().SingleAsync(u => u.UsuarioId == usuario.UsuarioId);
            Assert.Equal(novo, atualizado.Email);
            Assert.Equal(novo.ToUpperInvariant(), atualizado.EmailNormalizado);
            Assert.True(atualizado.EmailConfirmado);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM usuarios.ConfirmacoesEmail WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM seguranca.TokensRecuperacaoSenha WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM seguranca.SolicitacoesRecuperacaoSenha WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM seguranca.TokensAtualizacao WHERE SessaoId IN
                    (SELECT SessaoId FROM seguranca.Sessoes WHERE UsuarioId = {usuario.UsuarioId});
                DELETE FROM seguranca.Sessoes WHERE UsuarioId = {usuario.UsuarioId};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
        }
    }

    private sealed class SenhaNaoComprometida : IVerificadorSenhaComprometida
    {
        public Task<ResultadoVerificacaoSenha> VerificarAsync(string senha, int timeoutSegundos, CancellationToken cancellationToken = default)
            => Task.FromResult(ResultadoVerificacaoSenha.NaoEncontrada);
    }

    [Fact]
    public async Task CadastroAgendaCodigoCifradoEConfirmacaoSoAtivaUmaVez()
    {
        var conexao = Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
            ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(conexao).Options);
        Assert.Equal("ParallelMe_Test", await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());

        var chave = RandomNumberGenerator.GetBytes(32);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConfirmacaoEmail:ChaveHmac"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["ConfirmacaoEmail:ChaveOutbox"] = Convert.ToBase64String(chave),
            ["ConfirmacaoEmail:Smtp:Host"] = "127.0.0.1",
            ["ConfirmacaoEmail:Smtp:Porta"] = "1",
            ["ConfirmacaoEmail:Smtp:Remetente"] = "teste@parallelme.local"
        }).Build();
        var confirmacao = new ConfirmacaoEmail(db, new ParametroSistemaService(new ParametroSistemaRepository(db)), config);
        var repositorio = new UsuarioRepository(db, confirmacao);
        var email = $"confirmacao-{Guid.NewGuid():N}@parallelme.local";
        var senha = new PasswordHasher().GerarHash("ConfirmarTeste123!abc");
        var agora = DateTime.UtcNow;
        var usuario = Usuario.Criar("Maria", "Teste", email, email.ToUpperInvariant(),
            new DateOnly(1990, 1, 1), "1.0", agora, "1.0", agora,
            senha.PasswordHash, senha.AlgoritmoHash, senha.ParametrosHash);

        try
        {
            await repositorio.AdicionarAsync(usuario);
            await repositorio.SalvarAlteracoesAsync();
            db.ChangeTracker.Clear();
            await confirmacao.SolicitarAsync(email, default);

            var id = await db.Database.SqlQuery<Guid>($"""
                SELECT EmailOutboxId AS [Value] FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario.UsuarioId}
                """).SingleAsync();
            var bytes = await db.Database.SqlQuery<byte[]>($"""
                SELECT CorpoCifrado AS [Value] FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {id}
                """).SingleAsync();

            var texto = new byte[bytes.Length - 28];
            using var aes = new AesGcm(chave, 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), texto,
                Encoding.UTF8.GetBytes($"{id:N}:corpo"));
            var codigo = Regex.Match(Encoding.UTF8.GetString(texto), "[0-9]{6}").Value;
            Assert.Equal(6, codigo.Length);
            Assert.False(await confirmacao.ConfirmarAsync(email, codigo == "000000" ? "111111" : "000000", default));
            Assert.True(await confirmacao.ConfirmarAsync(email, codigo, default));
            Assert.False(await confirmacao.ConfirmarAsync(email, codigo, default));
            Assert.Equal(StatusContaEnum.Ativa, (await repositorio.ObterPorIdAsync(usuario.UsuarioId))?.StatusConta);

            var entrega = new EntregaConfirmacaoEmail(db, confirmacao, new TransporteEmailTransacional(config));
            Assert.True(await entrega.ProcessarAsync(default));
            Assert.Equal("CANCELADO", await db.Database.SqlQuery<string>($"""
                SELECT StatusProcessamento AS [Value] FROM notificacoes.EmailOutbox WHERE EmailOutboxId = {id}
                """).SingleAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM notificacoes.EmailOutboxTentativas WHERE EmailOutboxId IN
                    (SELECT EmailOutboxId FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario.UsuarioId});
                DELETE FROM notificacoes.EmailOutbox WHERE UsuarioId = {usuario.UsuarioId};
                DELETE FROM usuarios.ConfirmacoesEmail WHERE UsuarioId = {usuario.UsuarioId};
                """);
            await db.Credenciais.Where(c => c.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == usuario.UsuarioId).ExecuteDeleteAsync();
        }
    }
}
