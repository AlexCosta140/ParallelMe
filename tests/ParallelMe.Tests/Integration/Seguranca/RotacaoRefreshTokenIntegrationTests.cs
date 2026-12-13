using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
    

namespace ParallelMe.Tests.Integration.Seguranca;

public class RotacaoRefreshTokenIntegrationTests
{
    private static string ConnectionString => Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
        ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;";

    
        
    [Fact]
    public async Task EncerrarSessaoAsync_DeveEncerrarSomenteSessaoSolicitadaERevogarSeusTokens()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        try
        {
            var sessaoPrincipal = Sessao.Criar(
                usuarioId,
                null,
                "127.0.0.1",
                "Teste logout individual",
                DateTime.UtcNow.AddDays(30));

            var sessaoIndependente = Sessao.Criar(
                usuarioId,
                null,
                "127.0.0.1",
                "Sessao independente",
                DateTime.UtcNow.AddDays(30));

            var hashPrincipal = GerarHash();
            var hashIndependente = GerarHash();

            // Cria as duas sessões e seus respectivos tokens.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var tokenPrincipal = TokenAtualizacao.Criar(
                    sessaoPrincipal.SessaoId,
                    hashPrincipal,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoPrincipal,
                    tokenPrincipal);

                var tokenIndependente = TokenAtualizacao.Criar(
                    sessaoIndependente.SessaoId,
                    hashIndependente,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoIndependente,
                    tokenIndependente);
            }

            // Executa o logout somente da sessão principal.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                await repository.EncerrarSessaoAsync(
                    sessaoPrincipal.SessaoId,
                    "LOGOUT_USUARIO");
            }

            // Verifica o estado efetivamente persistido no SQL Server.
            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoEncerrada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoPrincipal.SessaoId);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoEncerrada.StatusSessao);

                Assert.Equal(
                    "LOGOUT_USUARIO",
                    sessaoEncerrada.MotivoEncerramento);

                Assert.NotNull(sessaoEncerrada.DataEncerramento);

                var tokenPrincipal = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoPrincipal.SessaoId);

                Assert.NotNull(tokenPrincipal.DataRevogacao);

                Assert.Equal(
                    "LOGOUT_USUARIO",
                    tokenPrincipal.MotivoRevogacao);

                // A sessão independente precisa continuar ativa.
                sessaoIndependente = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoIndependente.SessaoId);

                Assert.Equal(
                    Sessao.StatusAtiva,
                    sessaoIndependente.StatusSessao);

                var tokenIndependente = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoIndependente.SessaoId);

                Assert.Null(tokenIndependente.DataRevogacao);
                Assert.Null(tokenIndependente.DataUtilizacao);
            }
        }
        finally
        {
            // Remove somente os registros dos usuários criados pelo teste.
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            var sessoesDoTeste = limpeza.Sessoes
                .Where(x => x.UsuarioId == usuarioId);

            await limpeza.TokensAtualizacao
                .Where(x => sessoesDoTeste.Any(s => s.SessaoId == x.SessaoId))
                .ExecuteDeleteAsync();

            await sessoesDoTeste.ExecuteDeleteAsync();

            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task RefreshTokenAposLogout_DeveSerRejeitado()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);
        

        var sessao = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Teste refresh apos logout",
            DateTime.UtcNow.AddDays(30));

        var hashToken = GerarHash();

        try
        {
            // Cria a sessão e o refresh token.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var token = TokenAtualizacao.Criar(
                    sessao.SessaoId,
                    hashToken,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(sessao, token);
            }

            // Encerra a sessão.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                await repository.EncerrarSessaoAsync(
                    sessao.SessaoId,
                    "LOGOUT_USUARIO");
            }

            // Tenta renovar utilizando o hash do token revogado.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var resultado = await repository.RotacionarTokenAsync(
                    hashToken,
                    GerarHash(),
                    DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.TokenInvalido,
                    resultado.Resultado);
            }

            // Confirma que a sessão continua encerrada.
            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoVerificada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoVerificada.StatusSessao);

                var tokenVerificado = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.NotNull(tokenVerificado.DataRevogacao);
            }
        }
        finally
        {
            // Remove os registros criados pelo teste.
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
        }
    }

    
        
    [Fact]
    public async Task RefreshTokenAposLogoutTodos_DeveRejeitarTodosOsTokens()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        var sessaoPrincipal = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Primeira sessao",
            DateTime.UtcNow.AddDays(30));

        var sessaoSecundaria = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Segunda sessao",
            DateTime.UtcNow.AddDays(30));

        var hashPrincipal = GerarHash();
        var hashSecundario = GerarHash();

        try
        {
            // Cria as duas sessões e seus respectivos tokens.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var tokenPrincipal = TokenAtualizacao.Criar(
                    sessaoPrincipal.SessaoId,
                    hashPrincipal,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoPrincipal,
                    tokenPrincipal);

                var tokenSecundario = TokenAtualizacao.Criar(
                    sessaoSecundaria.SessaoId,
                    hashSecundario,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoSecundaria,
                    tokenSecundario);
            }

            // Encerra todas as sessões do usuário.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                await repository.EncerrarTodasSessoesAsync(
                    usuarioId,
                    "LOGOUT_TODOS_DISPOSITIVOS");
            }

            // Tenta renovar o primeiro token.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var resultadoPrincipal = await repository.RotacionarTokenAsync(
                    hashPrincipal,
                    GerarHash(),
                    DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.TokenInvalido,
                    resultadoPrincipal.Resultado);
            }

            // Tenta renovar o segundo token.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var resultadoSecundario = await repository.RotacionarTokenAsync(
                    hashSecundario,
                    GerarHash(),
                    DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.TokenInvalido,
                    resultadoSecundario.Resultado);
            }

            // Confirma que as duas sessões continuam encerradas.
            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoPrincipalVerificada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoPrincipal.SessaoId);

                var sessaoSecundariaVerificada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoSecundaria.SessaoId);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoPrincipalVerificada.StatusSessao);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoSecundariaVerificada.StatusSessao);
            }
        }
        finally
        {
            // Remove somente os registros criados pelo teste.
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x =>
                    x.SessaoId == sessaoPrincipal.SessaoId ||
                    x.SessaoId == sessaoSecundaria.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x =>
                    x.SessaoId == sessaoPrincipal.SessaoId ||
                    x.SessaoId == sessaoSecundaria.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
            
        }
    }

    
        
    [Fact]
    public async Task EncerrarTodasSessoesAsync_DeveEncerrarTodasSessoesDoUsuarioERevogarTodosOsTokens()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);
        Guid? outroUsuarioId = null;

        try
        {
            outroUsuarioId = await CriarUsuarioDeTesteAsync(options);

            var sessaoPrincipal = Sessao.Criar(
                usuarioId,
                null,
                "127.0.0.1",
                "Primeira sessao",
                DateTime.UtcNow.AddDays(30));

            var sessaoSecundaria = Sessao.Criar(
                usuarioId,
                null,
                "127.0.0.1",
                "Segunda sessao",
                DateTime.UtcNow.AddDays(30));

            var sessaoOutroUsuario = Sessao.Criar(
                outroUsuarioId.Value,
                null,
                "127.0.0.1",
                "Sessao de outro usuario",
                DateTime.UtcNow.AddDays(30));

            // Cria as três sessões e seus respectivos tokens.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var tokenPrincipal = TokenAtualizacao.Criar(
                    sessaoPrincipal.SessaoId,
                    GerarHash(),
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoPrincipal,
                    tokenPrincipal);

                var tokenSecundario = TokenAtualizacao.Criar(
                    sessaoSecundaria.SessaoId,
                    GerarHash(),
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoSecundaria,
                    tokenSecundario);

                var tokenOutroUsuario = TokenAtualizacao.Criar(
                    sessaoOutroUsuario.SessaoId,
                    GerarHash(),
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoOutroUsuario,
                    tokenOutroUsuario);
            }

            // Executa o logout de todos os dispositivos do usuário principal.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                await repository.EncerrarTodasSessoesAsync(
                    usuarioId,
                    "LOGOUT_TODOS_DISPOSITIVOS");
            }

            // Verifica o estado efetivamente persistido no SQL Server.
            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoPrincipalVerificada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoPrincipal.SessaoId);

                var sessaoSecundariaVerificada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoSecundaria.SessaoId);

                var sessaoOutroUsuarioVerificada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoOutroUsuario.SessaoId);

                // As duas sessões do usuário solicitado devem estar encerradas.
                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoPrincipalVerificada.StatusSessao);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoSecundariaVerificada.StatusSessao);

                Assert.Equal(
                    "LOGOUT_TODOS_DISPOSITIVOS",
                    sessaoPrincipalVerificada.MotivoEncerramento);

                Assert.Equal(
                    "LOGOUT_TODOS_DISPOSITIVOS",
                    sessaoSecundariaVerificada.MotivoEncerramento);

                Assert.NotNull(sessaoPrincipalVerificada.DataEncerramento);
                Assert.NotNull(sessaoSecundariaVerificada.DataEncerramento);

                // A sessão do outro usuário deve permanecer ativa.
                Assert.Equal(
                    Sessao.StatusAtiva,
                    sessaoOutroUsuarioVerificada.StatusSessao);

                Assert.Null(sessaoOutroUsuarioVerificada.DataEncerramento);

                // Verifica a revogação dos tokens do usuário solicitado.
                var tokenPrincipalVerificado = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoPrincipal.SessaoId);

                var tokenSecundarioVerificado = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoSecundaria.SessaoId);

                Assert.NotNull(tokenPrincipalVerificado.DataRevogacao);
                Assert.NotNull(tokenSecundarioVerificado.DataRevogacao);

                Assert.Equal(
                    "LOGOUT_TODOS_DISPOSITIVOS",
                    tokenPrincipalVerificado.MotivoRevogacao);

                Assert.Equal(
                    "LOGOUT_TODOS_DISPOSITIVOS",
                    tokenSecundarioVerificado.MotivoRevogacao);

                // O token do outro usuário não pode ser revogado.
                var tokenOutroUsuarioVerificado = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoOutroUsuario.SessaoId);

                Assert.Null(tokenOutroUsuarioVerificado.DataRevogacao);
                Assert.Null(tokenOutroUsuarioVerificado.DataUtilizacao);
            }
        }
        finally
        {
            // Remove somente os registros dos usuários criados pelo teste.
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            var sessoesDoTeste = limpeza.Sessoes
                .Where(x => x.UsuarioId == usuarioId || x.UsuarioId == outroUsuarioId);

            await limpeza.TokensAtualizacao
                .Where(x => sessoesDoTeste.Any(s => s.SessaoId == x.SessaoId))
                .ExecuteDeleteAsync();

            await sessoesDoTeste.ExecuteDeleteAsync();

            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId || x.UsuarioId == outroUsuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId || x.UsuarioId == outroUsuarioId)
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task RotacionarTokenAsync_QuandoTokenAnteriorEhReutilizado_DeveEncerrarSessaoERevogarTodosOsTokensDaSessao()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        var sessaoPrincipal = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Teste de integracao",
            DateTime.UtcNow.AddDays(30));

        var sessaoIndependente = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Outra sessao de teste",
            DateTime.UtcNow.AddDays(30));

        var hashA = GerarHash();
        var hashB = GerarHash();
        var hashC = GerarHash();
        var hashD = GerarHash();

        try
        {
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                Assert.True(await context.Database.CanConnectAsync());

                var repository = new AutenticacaoRepository(context);

                // Cria a primeira sessão e seu token inicial (A).
                var tokenA = TokenAtualizacao.Criar(
                    sessaoPrincipal.SessaoId,
                    hashA,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoPrincipal,
                    tokenA);

                // Cria uma segunda sessão independente.
                var tokenD = TokenAtualizacao.Criar(
                    sessaoIndependente.SessaoId,
                    hashD,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(
                    sessaoIndependente,
                    tokenD);

                // Primeira renovação: A -> B.
                var primeiraRotacao =
                    await repository.RotacionarTokenAsync(
                        hashA,
                        hashB,
                        DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.Sucesso,
                    primeiraRotacao.Resultado);

                // Segunda renovação: B -> C.
                var segundaRotacao =
                    await repository.RotacionarTokenAsync(
                        hashB,
                        hashC,
                        DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.Sucesso,
                    segundaRotacao.Resultado);

                // Reutilização maliciosa do token A, já utilizado.
                var reutilizacao =
                    await repository.RotacionarTokenAsync(
                        hashA,
                        GerarHash(),
                        DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.TokenReutilizado,
                    reutilizacao.Resultado);
            }

            // Consulta novamente usando outro DbContext,
            // garantindo que estamos lendo o estado persistido no SQL Server.
            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoEncerrada = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.SessaoId == sessaoPrincipal.SessaoId);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoEncerrada.StatusSessao);

                Assert.Equal(
                    "REUTILIZACAO_TOKEN",
                    sessaoEncerrada.MotivoEncerramento);

                Assert.NotNull(sessaoEncerrada.DataEncerramento);

                var tokensPrincipais = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .Where(x => x.SessaoId == sessaoPrincipal.SessaoId)
                    .OrderBy(x => x.TokenAtualizacaoId)
                    .ToListAsync();

                Assert.Equal(3, tokensPrincipais.Count);

                Assert.All(tokensPrincipais, token =>
                {
                    Assert.NotNull(token.DataRevogacao);

                    Assert.Equal(
                        "REUTILIZACAO_TOKEN",
                        token.MotivoRevogacao);
                });

                // A outra sessão não pode ser afetada.
                var sessaoIndependentePersistida =
                    await verificacao.Sessoes
                        .AsNoTracking()
                        .SingleAsync(x =>
                            x.SessaoId == sessaoIndependente.SessaoId);

                Assert.Equal(
                    Sessao.StatusAtiva,
                    sessaoIndependentePersistida.StatusSessao);

                var tokenIndependente = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessaoIndependente.SessaoId);

                Assert.Null(tokenIndependente.DataRevogacao);
                Assert.Null(tokenIndependente.DataUtilizacao);
            }
        }
        finally
        {
            // Remove somente os registros criados por este teste.
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x =>
                    x.SessaoId == sessaoPrincipal.SessaoId ||
                    x.SessaoId == sessaoIndependente.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x =>
                    x.SessaoId == sessaoPrincipal.SessaoId ||
                    x.SessaoId == sessaoIndependente.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
            
        }
    }

        
        
    [Fact]
    public async Task RotacionarTokenAsync_ComTokenRevogado_DeveRecusarRenovacaoESemEncerrarSessao()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        var sessao = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Teste de token revogado",
            DateTime.UtcNow.AddDays(30));

        var hashOriginal = GerarHash();
        var hashNovo = GerarHash();

        try
        {
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var token = TokenAtualizacao.Criar(
                    sessao.SessaoId,
                    hashOriginal,
                    DateTime.UtcNow.AddDays(30));

                token.Revogar("TESTE_REVOGACAO");

                await repository.CriarSessaoAsync(sessao, token);
            }

            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var resultado = await repository.RotacionarTokenAsync(
                    hashOriginal,
                    hashNovo,
                    DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.TokenInvalido,
                    resultado.Resultado);
            }

            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoPersistida = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.Equal(
                    Sessao.StatusAtiva,
                    sessaoPersistida.StatusSessao);

                var tokenPersistido = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.NotNull(tokenPersistido.DataRevogacao);

                Assert.Equal(
                    "TESTE_REVOGACAO",
                    tokenPersistido.MotivoRevogacao);

                Assert.Null(tokenPersistido.DataUtilizacao);

                Assert.Single(
                    await verificacao.TokensAtualizacao
                        .Where(x => x.SessaoId == sessao.SessaoId)
                        .ToListAsync());
            }
        }
        finally
        {
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
            
        }
    }

    
        
    [Fact]
    public async Task RotacionarTokenAsync_ComTokenExpirado_DeveRecusarRenovacaoESemEncerrarSessao()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        var sessao = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Teste de token expirado",
            DateTime.UtcNow.AddDays(30));

        var hashOriginal = GerarHash();
        var hashNovo = GerarHash();

        try
        {
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var token = TokenAtualizacao.Criar(
                    sessao.SessaoId,
                    hashOriginal,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(sessao, token);
                // Simula a passagem do tempo após a criação do token.
                // A alteração é feita diretamente no banco de testes.
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $@"UPDATE [seguranca].[TokensAtualizacao]
               SET
                   [DataCriacao] = DATEADD(MINUTE, -20, SYSUTCDATETIME()),
                   [DataExpiracao] = DATEADD(MINUTE, -10, SYSUTCDATETIME())
               WHERE [SessaoId] = {sessao.SessaoId}");
            }

            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var resultado = await repository.RotacionarTokenAsync(
                    hashOriginal,
                    hashNovo,
                    DateTime.UtcNow.AddDays(30));

                Assert.Equal(
                    ResultadoRotacaoToken.TokenExpirado,
                    resultado.Resultado);
            }

            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoPersistida = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.Equal(
                    Sessao.StatusAtiva,
                    sessaoPersistida.StatusSessao);

                var tokenPersistido = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.True(tokenPersistido.DataExpiracao <= DateTime.UtcNow);
                Assert.Null(tokenPersistido.DataUtilizacao);
                Assert.Null(tokenPersistido.DataRevogacao);

                Assert.Single(
                    await verificacao.TokensAtualizacao
                        .Where(x => x.SessaoId == sessao.SessaoId)
                        .ToListAsync());
            }
        }
        finally
        {
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
            
        }
    }

    
    
        
    [Fact]
    public async Task RotacionarTokenAsync_ComDuasSolicitacoesSimultaneas_DeveImpedirDuplaRenovacao()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        var sessao = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Teste de concorrencia",
            DateTime.UtcNow.AddDays(30));

        var hashOriginal = GerarHash();
        var hashNovoA = GerarHash();
        var hashNovoB = GerarHash();

        try
        {
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var token = TokenAtualizacao.Criar(
                    sessao.SessaoId,
                    hashOriginal,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(sessao, token);
            }

            var inicio = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            async Task<RotacaoTokenResultado> ExecutarRotacaoAsync(byte[] novoHash)
            {
                await inicio.Task;

                await using var context = new ParallelMeDbContext(options);

                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                return await repository.RotacionarTokenAsync(
                    hashOriginal,
                    novoHash,
                    DateTime.UtcNow.AddDays(30));
            }

            var tarefaA = ExecutarRotacaoAsync(hashNovoA);
            var tarefaB = ExecutarRotacaoAsync(hashNovoB);

            inicio.SetResult(true);

            var resultados = await Task.WhenAll(tarefaA, tarefaB);

            Assert.Single(resultados, x => x.Resultado == ResultadoRotacaoToken.Sucesso);

            Assert.Single(resultados, x => x.Resultado == ResultadoRotacaoToken.TokenReutilizado);

            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoPersistida = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoPersistida.StatusSessao);

                Assert.Equal(
                    "REUTILIZACAO_TOKEN",
                    sessaoPersistida.MotivoEncerramento);

                var tokens = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .Where(x => x.SessaoId == sessao.SessaoId)
                    .ToListAsync();

                Assert.Equal(2, tokens.Count);

                Assert.All(tokens, x => Assert.NotNull(x.DataRevogacao));
            }
        }
        finally
        {
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
            
        }
    }

        
        
    [Fact]
    public async Task LogoutERefreshToken_Simultaneos_DevemGarantirSessaoEncerradaETodosTokensRevogados()
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        var usuarioId = await CriarUsuarioDeTesteAsync(options);

        var sessao = Sessao.Criar(
            usuarioId,
            null,
            "127.0.0.1",
            "Teste concorrencia logout e refresh",
            DateTime.UtcNow.AddDays(30));

        var hashOriginal = GerarHash();
        var hashNovo = GerarHash();

        try
        {
            // Cria a sessão e seu refresh token inicial.
            await using (var context = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                var token = TokenAtualizacao.Criar(
                    sessao.SessaoId,
                    hashOriginal,
                    DateTime.UtcNow.AddDays(30));

                await repository.CriarSessaoAsync(sessao, token);
            }

            var inicio = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            // Executa o logout em um DbContext independente.
            async Task ExecutarLogoutAsync()
            {
                await inicio.Task;

                await using var context = new ParallelMeDbContext(options);

                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                await repository.EncerrarSessaoAsync(
                    sessao.SessaoId,
                    "LOGOUT_USUARIO");
            }

            // Executa a renovação em outro DbContext independente.
            async Task<RotacaoTokenResultado> ExecutarRefreshAsync()
            {
                await inicio.Task;

                await using var context = new ParallelMeDbContext(options);

                GarantirBancoDeTeste(context);

                var repository = new AutenticacaoRepository(context);

                return await repository.RotacionarTokenAsync(
                    hashOriginal,
                    hashNovo,
                    DateTime.UtcNow.AddDays(30));
            }

            var tarefaLogout = ExecutarLogoutAsync();
            var tarefaRefresh = ExecutarRefreshAsync();

            // Libera as duas operações para começarem simultaneamente.
            inicio.SetResult(true);

            await Task.WhenAll(tarefaLogout, tarefaRefresh);

            var resultadoRefresh = await tarefaRefresh;

            // A renovação pode vencer a disputa ou ser rejeitada pelo logout.
            Assert.True(
                resultadoRefresh.Resultado == ResultadoRotacaoToken.Sucesso ||
                resultadoRefresh.Resultado == ResultadoRotacaoToken.TokenInvalido,
                $"Resultado inesperado: {resultadoRefresh.Resultado}");

            // Confere o estado final diretamente no SQL Server.
            await using (var verificacao = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(verificacao);

                var sessaoPersistida = await verificacao.Sessoes
                    .AsNoTracking()
                    .SingleAsync(x => x.SessaoId == sessao.SessaoId);

                Assert.Equal(
                    Sessao.StatusEncerrada,
                    sessaoPersistida.StatusSessao);

                Assert.Equal(
                    "LOGOUT_USUARIO",
                    sessaoPersistida.MotivoEncerramento);

                Assert.NotNull(sessaoPersistida.DataEncerramento);

                var tokens = await verificacao.TokensAtualizacao
                    .AsNoTracking()
                    .Where(x => x.SessaoId == sessao.SessaoId)
                    .ToListAsync();

                // Se o refresh venceu, haverá dois tokens.
                // Se o logout venceu, haverá somente o token original.
                var quantidadeEsperada =
                    resultadoRefresh.Resultado == ResultadoRotacaoToken.Sucesso
                        ? 2
                        : 1;

                Assert.Equal(quantidadeEsperada, tokens.Count);

                // Independentemente da ordem, todos precisam estar revogados.
                Assert.All(tokens, token =>
                {
                    Assert.NotNull(token.DataRevogacao);

                    Assert.Equal(
                        "LOGOUT_USUARIO",
                        token.MotivoRevogacao);
                });
            }
        }
        finally
        {
            // Remove somente os registros criados pelo teste.
            await using var limpeza = new ParallelMeDbContext(options);

            GarantirBancoDeTeste(limpeza);

            await limpeza.TokensAtualizacao
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();

            await limpeza.Sessoes
                .Where(x => x.SessaoId == sessao.SessaoId)
                .ExecuteDeleteAsync();
            
            await limpeza.Credenciais
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();

            await limpeza.Usuarios
                .Where(x => x.UsuarioId == usuarioId)
                .ExecuteDeleteAsync();
            
        }
    }

    
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevogacaoSeletiva_DeveRespeitarTransacaoExterna(bool confirmar)
    {
        var options = new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(ConnectionString).Options;
        var id = await CriarUsuarioDeTesteAsync(options);
        var a = Sessao.Criar(id, null, null, null, DateTime.UtcNow.AddDays(1));
        var b = Sessao.Criar(id, null, null, null, DateTime.UtcNow.AddDays(1));
        try
        {
            await using (var contexto = new ParallelMeDbContext(options))
            {
                GarantirBancoDeTeste(contexto);
                var repo = new AutenticacaoRepository(contexto);
                await repo.CriarSessaoAsync(a, TokenAtualizacao.Criar(a.SessaoId, GerarHash(), a.DataExpiracao));
                await repo.CriarSessaoAsync(b, TokenAtualizacao.Criar(b.SessaoId, GerarHash(), b.DataExpiracao));
                await using var tx = await contexto.Database.BeginTransactionAsync();
                await repo.EncerrarOutrasSessoesAsync(id, a.SessaoId, "ALTERACAO_SENHA");
                if (confirmar) await tx.CommitAsync(); else await tx.RollbackAsync();
            }
            await using var consulta = new ParallelMeDbContext(options);
            GarantirBancoDeTeste(consulta);
            var sessoes = await consulta.Sessoes.AsNoTracking().Where(s => s.UsuarioId == id).ToListAsync();
            Assert.Equal(Sessao.StatusAtiva, sessoes.Single(s => s.SessaoId == a.SessaoId).StatusSessao);
            Assert.Equal(confirmar ? Sessao.StatusEncerrada : Sessao.StatusAtiva,
                sessoes.Single(s => s.SessaoId == b.SessaoId).StatusSessao);
            var tokens = await consulta.TokensAtualizacao.AsNoTracking()
                .Where(x => x.SessaoId == a.SessaoId || x.SessaoId == b.SessaoId).ToListAsync();
            Assert.Null(tokens.Single(x => x.SessaoId == a.SessaoId).DataRevogacao);
            Assert.Equal(confirmar, tokens.Single(x => x.SessaoId == b.SessaoId).DataRevogacao.HasValue);
        }
        finally
        {
            await using var limpeza = new ParallelMeDbContext(options);
            GarantirBancoDeTeste(limpeza);
            await limpeza.TokensAtualizacao.Where(x => x.SessaoId == a.SessaoId || x.SessaoId == b.SessaoId).ExecuteDeleteAsync();
            await limpeza.Sessoes.Where(x => x.UsuarioId == id).ExecuteDeleteAsync();
            await limpeza.Credenciais.Where(x => x.UsuarioId == id).ExecuteDeleteAsync();
            await limpeza.Usuarios.Where(x => x.UsuarioId == id).ExecuteDeleteAsync();
        }
    }

    private static DbContextOptions<ParallelMeDbContext> OpcoesConcorrencia() =>
        new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(ConnectionString, o => o.CommandTimeout(30)).Options;

    private static async Task ComUsuarioConcorrencia(Func<DbContextOptions<ParallelMeDbContext>, Guid, Task> teste)
    {
        var options = OpcoesConcorrencia();
        var id = await CriarUsuarioDeTesteAsync(options);
        try { await teste(options, id); }
        finally
        {
            await using var db = new ParallelMeDbContext(options);
            GarantirBancoDeTeste(db);
            await db.TokensAtualizacao.Where(t => db.Sessoes.Any(s => s.UsuarioId == id && s.SessaoId == t.SessaoId)).ExecuteDeleteAsync();
            await db.Sessoes.Where(s => s.UsuarioId == id).ExecuteDeleteAsync();
            await db.Credenciais.Where(c => c.UsuarioId == id).ExecuteDeleteAsync();
            await db.Usuarios.Where(u => u.UsuarioId == id).ExecuteDeleteAsync();
        }
    }

    private static async Task<CredencialAutenticacao> Capturar(ParallelMeDbContext db, Guid id)
    {
        GarantirBancoDeTeste(db);
        var u = await db.Usuarios.AsNoTracking().Include(x => x.Credencial).SingleAsync(x => x.UsuarioId == id);
        return CredencialAutenticacao.Obter(u, u.Credencial!);
    }

    private static Task<bool> Confirmar(ParallelMeDbContext db, CredencialAutenticacao original)
    {
        var s = Sessao.Criar(original.UsuarioId, null, null, null, DateTime.UtcNow.AddDays(1));
        return new AutenticacaoRepository(db).ConfirmarLoginAsync(original, s, TokenAtualizacao.Criar(s.SessaoId, GerarHash(), s.DataExpiracao));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CredencialDesatualizada_NaoAutorizaNemIncrementa(bool mudarFlag) => ComUsuarioConcorrencia(async (options, id) =>
    {
        await using var leitura = new ParallelMeDbContext(options);
        var original = await Capturar(leitura, id);
        await using (var alteracao = new ParallelMeDbContext(options))
        {
            GarantirBancoDeTeste(alteracao);
            if (mudarFlag)
                await alteracao.Credenciais.Where(c => c.UsuarioId == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ExigirTrocaSenha, true));
            else
                await alteracao.Credenciais.Where(c => c.UsuarioId == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.PasswordHash, "hash-alterado-teste"));
        }
        Assert.False(await Confirmar(leitura, original));
        Assert.Null(await new ParallelMe.Infrastructure.Repositories.Usuarios.UsuarioRepository(leitura).RegistrarFalhaLoginAsync(original, 5, 15));
        Assert.Equal((short)0, await leitura.Usuarios.Where(u => u.UsuarioId == id).Select(u => u.FalhasLoginConsecutivas).SingleAsync());
        Assert.False(await leitura.Sessoes.AnyAsync(s => s.UsuarioId == id));
    });

    [Fact]
    public Task FalhasSimultaneas_BloqueiamUmaVezEImpedemLogin() => ComUsuarioConcorrencia(async (options, id) =>
    {
        await using var consulta = new ParallelMeDbContext(options);
        var original = await Capturar(consulta, id);
        var inicio = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tarefas = Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = new ParallelMeDbContext(options);
            GarantirBancoDeTeste(db);
            await inicio.Task;
            return await new ParallelMe.Infrastructure.Repositories.Usuarios.UsuarioRepository(db).RegistrarFalhaLoginAsync(original, 5, 15);
        }).ToArray();
        inicio.SetResult(true);
        var resultados = await Task.WhenAll(tarefas);
        Assert.Single(resultados, x => x.HasValue);
        var u = await consulta.Usuarios.AsNoTracking().SingleAsync(x => x.UsuarioId == id);
        Assert.Equal((short)0, u.FalhasLoginConsecutivas);
        Assert.NotNull(u.BloqueadoAte);
        Assert.True(u.BloqueadoAte > DateTime.UtcNow);
        Assert.False(await Confirmar(consulta, original));
        Assert.False(await consulta.Sessoes.AnyAsync(s => s.UsuarioId == id));
    });

    [Fact]
    public Task LoginELogoutGeral_ResultadoConsistente() => ComUsuarioConcorrencia(async (options, id) =>
    {
        await using var consulta = new ParallelMeDbContext(options);
        var original = await Capturar(consulta, id);
        await using var login = new ParallelMeDbContext(options);
        await using var logout = new ParallelMeDbContext(options);
        GarantirBancoDeTeste(login); GarantirBancoDeTeste(logout);
        var a = Confirmar(login, original);
        var b = new AutenticacaoRepository(logout).EncerrarTodasSessoesAsync(id, "LOGOUT_TESTE");
        await Task.WhenAll(a, b);
        Assert.True(await a);
        var sessao = await consulta.Sessoes.AsNoTracking().SingleAsync(s => s.UsuarioId == id);
        var token = await consulta.TokensAtualizacao.AsNoTracking().SingleAsync(t => t.SessaoId == sessao.SessaoId);
        Assert.Equal(sessao.StatusSessao == Sessao.StatusEncerrada, token.DataRevogacao.HasValue);
    });

    [Fact]
    public Task FalhaAoInserirToken_ReverteLogin() => ComUsuarioConcorrencia(async (options, id) =>
    {
        await using var db = new ParallelMeDbContext(options);
        var original = await Capturar(db, id);
        var repo = new AutenticacaoRepository(db);
        await new ParallelMe.Infrastructure.Repositories.Usuarios.UsuarioRepository(db).RegistrarFalhaLoginAsync(original, 5, 15);
        var hash = GerarHash();
        var primeira = Sessao.Criar(id, null, null, null, DateTime.UtcNow.AddDays(1));
        await repo.CriarSessaoAsync(primeira, TokenAtualizacao.Criar(primeira.SessaoId, hash, primeira.DataExpiracao));
        db.ChangeTracker.Clear();
        var antes = await db.Usuarios.AsNoTracking().SingleAsync(u => u.UsuarioId == id);
        var segunda = Sessao.Criar(id, null, null, null, DateTime.UtcNow.AddDays(1));
        await Assert.ThrowsAsync<DbUpdateException>(() => repo.ConfirmarLoginAsync(original, segunda, TokenAtualizacao.Criar(segunda.SessaoId, hash, segunda.DataExpiracao)));
        await using var consulta = new ParallelMeDbContext(options);
        GarantirBancoDeTeste(consulta);
        var depois = await consulta.Usuarios.AsNoTracking().SingleAsync(u => u.UsuarioId == id);
        Assert.Equal(antes.FalhasLoginConsecutivas, depois.FalhasLoginConsecutivas);
        Assert.Equal(antes.DataUltimoAcesso, depois.DataUltimoAcesso);
        Assert.Equal(antes.DataAlteracao, depois.DataAlteracao);
        Assert.False(await consulta.Sessoes.AnyAsync(s => s.SessaoId == segunda.SessaoId));
    });

    private static async Task<Guid> CriarUsuarioDeTesteAsync(
        DbContextOptions<ParallelMeDbContext> options)
    {
        var agora = DateTime.UtcNow;

        var email = $"teste-{Guid.NewGuid():N}@parallelme.local";

        var usuario = Usuario.Criar(
            nome: "Usuario",
            sobrenome: "Teste",
            email: email,
            emailNormalizado: email.ToUpperInvariant(),
            dataNascimento: new DateOnly(1990, 1, 1),
            versaoTermos: "1.0",
            dataAceiteTermos: agora,
            versaoPrivacidade: "1.0",
            dataAceitePrivacidade: agora,
            passwordHash: "hash-de-teste",
            algoritmoHash: "ASP.NETCorePasswordHasher",
            parametrosHash: null);

        usuario.ConfirmarEmail();

        await using var context = new ParallelMeDbContext(options);

        GarantirBancoDeTeste(context);

        context.Usuarios.Add(usuario);

        await context.SaveChangesAsync();

        return usuario.UsuarioId;
    }
    
    
    private static byte[] GerarHash()
    {
        return SHA256.HashData(Guid.NewGuid().ToByteArray());
    }

    private static void GarantirBancoDeTeste(
        ParallelMeDbContext context)
    {
        var banco = context.Database.GetDbConnection().Database;

        if (!string.Equals(
                banco,
                "ParallelMe_Test",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Teste cancelado: o banco precisa ser ParallelMe_Test.");
        }
    }
}
