using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Tests.Seguranca.Autenticacao;

public sealed class AutenticacaoServiceTests
{
    [Fact]
    public async Task RenovarAsync_ComRefreshTokenValido_DeveGerarNovosTokensESemCriarNovaSessao()
    {
        var usuario = CriarUsuarioAtivo();

        var usuarioRepository = new UsuarioRepositoryFake(usuario);
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var sessaoId = Guid.NewGuid();
        var expiracaoSessao = DateTime.UtcNow.AddDays(10);

        autenticacaoRepository.ResultadoRotacaoConfigurado =
            new RotacaoTokenResultado(
                ResultadoRotacaoToken.Sucesso,
                usuario.UsuarioId,
                sessaoId,
                expiracaoSessao);

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var resultado = await service.RenovarAsync(
            new RenovarTokenRequest("refresh-token-ficticio"));

        Assert.True(resultado.Sucesso);
        Assert.Equal("TOKEN_RENOVADO", resultado.Codigo);
        Assert.False(string.IsNullOrWhiteSpace(resultado.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(resultado.RefreshToken));
        Assert.False(resultado.ExigeTrocaSenha);

        Assert.Equal(1, autenticacaoRepository.TentativasRotacaoToken);
        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);
    }

    [Fact]
    public async Task RenovarAsync_ComRefreshTokenInvalido_DeveRejeitarRenovacao()
    {
        var usuarioRepository = new UsuarioRepositoryFake();
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var resultado = await service.RenovarAsync(
            new RenovarTokenRequest("refresh-token-ficticio"));

        Assert.False(resultado.Sucesso);
        Assert.Equal("SESSAO_INVALIDA", resultado.Codigo);
        Assert.Equal(1, autenticacaoRepository.TentativasRotacaoToken);
        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);
    }

    [Fact]
    public async Task RenovarAsync_ComRefreshTokenVazio_DeveRejeitarRenovacao()
    {
        var usuarioRepository = new UsuarioRepositoryFake();
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var resultado = await service.RenovarAsync(
            new RenovarTokenRequest(string.Empty));

        Assert.False(resultado.Sucesso);
        Assert.Null(resultado.AccessToken);
        Assert.Null(resultado.RefreshToken);

        Assert.Equal(0, autenticacaoRepository.TentativasRotacaoToken);
        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);
    }

    [Fact]
    public async Task AutenticarAsync_ComCredenciaisValidas_DeveCriarSessaoERetornarTokens()
    {
        var agora = DateTime.UtcNow;

        var usuario = Usuario.Criar(
            "Usuario",
            "Teste",
            "valido@parallelme.com",
            "VALIDO@PARALLELME.COM",
            new DateOnly(1990, 1, 1),
            "1.0",
            agora,
            "1.0",
            agora,
            "hash-ficticio",
            "PBKDF2-HMAC-SHA256",
            "{}");

        usuario.ConfirmarEmail();

        var usuarioRepository = new UsuarioRepositoryFake(usuario)
        {
            PermitirLoginBemSucedido = true
        };

        var autenticacaoRepository = new AutenticacaoRepositoryFake();

        var passwordHasher = new PasswordHasherFake
        {
            SenhaCorreta = true
        };

        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var request = new AutenticarUsuarioRequest(
            "valido@parallelme.com",
            "SenhaCorreta123!");

        var resultado = await service.AutenticarAsync(
            request,
            "127.0.0.1",
            "Teste automatizado");

        Assert.True(resultado.Sucesso);
        Assert.NotNull(resultado.AccessToken);
        Assert.NotNull(resultado.RefreshToken);
        Assert.NotNull(resultado.AccessTokenExpiraEm);
        Assert.False(resultado.ExigeTrocaSenha);

        Assert.Equal(1, passwordHasher.QuantidadeVerificacoes);
        Assert.Equal(0, usuarioRepository.FalhasRegistradas);
        Assert.Equal(1, autenticacaoRepository.SessoesCriadas);
    }

    [Fact]
    public async Task AutenticarAsync_ComSenhaIncorreta_DeveAplicarPoliticaDeCincoTentativasEQuinzeMinutos()
    {
        var agora = DateTime.UtcNow;

        var usuario = Usuario.Criar(
            "Usuario",
            "Teste",
            "bloqueio@parallelme.com",
            "BLOQUEIO@PARALLELME.COM",
            new DateOnly(1990, 1, 1),
            "1.0",
            agora,
            "1.0",
            agora,
            "hash-ficticio",
            "PBKDF2-HMAC-SHA256",
            "{}");

        usuario.ConfirmarEmail();

        var usuarioRepository = new UsuarioRepositoryFake(usuario);
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var request = new AutenticarUsuarioRequest(
            "bloqueio@parallelme.com",
            "SenhaErrada123!");

        var resultado = await service.AutenticarAsync(
            request,
            "127.0.0.1",
            "Teste automatizado");

        Assert.False(resultado.Sucesso);

        Assert.Equal(5, usuarioRepository.LimiteTentativasRecebido);
        Assert.Equal(15, usuarioRepository.DuracaoBloqueioRecebida);

        Assert.Equal(1, usuarioRepository.FalhasRegistradas);
        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);

        Assert.Equal(StatusContaEnum.Ativa, usuario.StatusConta);
    }

    [Fact]
    public async Task AutenticarAsync_ComSenhaIncorreta_DeveRegistrarFalhaDeLogin()
    {
        var agora = DateTime.UtcNow;

        var usuario = Usuario.Criar(
            "Usuario",
            "Teste",
            "ativo@parallelme.com",
            "ATIVO@PARALLELME.COM",
            new DateOnly(1990, 1, 1),
            "1.0",
            agora,
            "1.0",
            agora,
            "hash-ficticio",
            "PBKDF2-HMAC-SHA256",
            "{}");

        usuario.ConfirmarEmail();

        var usuarioRepository = new UsuarioRepositoryFake(usuario);
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var request = new AutenticarUsuarioRequest(
            "ativo@parallelme.com",
            "SenhaErrada123!");

        var resultado = await service.AutenticarAsync(
            request,
            "127.0.0.1",
            "Teste automatizado");

        Assert.False(resultado.Sucesso);
        Assert.Equal("AUTENTICACAO_INVALIDA", resultado.Codigo);
        Assert.Equal("E-mail ou senha inválidos.", resultado.Mensagem);

        Assert.Null(resultado.AccessToken);
        Assert.Null(resultado.RefreshToken);

        Assert.Equal(1, usuarioRepository.ConsultasPorEmail);
        Assert.Equal(1, usuarioRepository.FalhasRegistradas);

        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);
        Assert.Equal(1, passwordHasher.QuantidadeVerificacoes);
    }

    [Fact]
    public async Task AutenticarAsync_ComContaPendente_DeveRejeitarAutenticacao()
    {
        var usuario = Usuario.Criar(
            "Usuario",
            "Teste",
            "pendente@parallelme.com",
            "PENDENTE@PARALLELME.COM",
            new DateOnly(1990, 1, 1),
            "1.0",
            DateTime.UtcNow,
            "1.0",
            DateTime.UtcNow,
            "hash-ficticio",
            "PBKDF2-HMAC-SHA256",
            "{}");

        var usuarioRepository = new UsuarioRepositoryFake(usuario);
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var request = new AutenticarUsuarioRequest(
            "pendente@parallelme.com",
            "SenhaDeTeste123!");

        var resultado = await service.AutenticarAsync(
            request,
            "127.0.0.1",
            "Teste automatizado");

        Assert.False(resultado.Sucesso);
        Assert.Equal("AUTENTICACAO_INVALIDA", resultado.Codigo);
        Assert.Null(resultado.AccessToken);
        Assert.Null(resultado.RefreshToken);

        Assert.Equal(1, usuarioRepository.ConsultasPorEmail);
        Assert.Equal(0, usuarioRepository.FalhasRegistradas);
        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);
        Assert.True(passwordHasher.QuantidadeVerificacoes > 0);
    }

    [Fact]
    public async Task AutenticarAsync_ComDadosVazios_DeveRejeitarAutenticacao()
    {
        var usuarioRepository = new UsuarioRepositoryFake();
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var request = new AutenticarUsuarioRequest(
            string.Empty,
            string.Empty);

        var resultado = await service.AutenticarAsync(
            request,
            "127.0.0.1",
            "Teste automatizado");

        Assert.False(resultado.Sucesso);
        Assert.Equal("AUTENTICACAO_INVALIDA", resultado.Codigo);
        Assert.Null(resultado.AccessToken);
        Assert.Null(resultado.RefreshToken);

        Assert.Equal(0, usuarioRepository.ConsultasPorEmail);
        Assert.True(passwordHasher.QuantidadeVerificacoes > 0);
    }

    [Fact]
    public async Task AutenticarAsync_ComEmailInexistente_DeveRejeitarAutenticacao()
    {
        var usuarioRepository = new UsuarioRepositoryFake();
        var autenticacaoRepository = new AutenticacaoRepositoryFake();
        var passwordHasher = new PasswordHasherFake();
        var tokenService = new TokenServiceFake();

        var service = CriarService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService);

        var request = new AutenticarUsuarioRequest(
            "inexistente@parallelme.com",
            "SenhaDeTeste123!");

        var resultado = await service.AutenticarAsync(
            request,
            "127.0.0.1",
            "Teste automatizado");

        Assert.False(resultado.Sucesso);
        Assert.Equal("AUTENTICACAO_INVALIDA", resultado.Codigo);
        Assert.Equal("E-mail ou senha inválidos.", resultado.Mensagem);

        Assert.Null(resultado.AccessToken);
        Assert.Null(resultado.RefreshToken);

        Assert.Equal(1, usuarioRepository.ConsultasPorEmail);
        Assert.True(passwordHasher.QuantidadeVerificacoes > 0);

        Assert.Equal(0, usuarioRepository.FalhasRegistradas);
        Assert.Equal(0, autenticacaoRepository.SessoesCriadas);
    }

    // ============================================================
    // Testes de encerramento de sessões
    // ============================================================

    [Fact]
    public async Task EncerrarSessaoAsync_ComSessaoDoProprioUsuario_DeveEncerrarSessao()
    {
        var usuarioId = Guid.NewGuid();
        var sessaoId = Guid.NewGuid();

        var sessao = CriarSessao(usuarioId, sessaoId);

        var autenticacaoRepository = new AutenticacaoRepositoryFake
        {
            SessaoConfigurada = sessao
        };

        var service = CriarService(
            new UsuarioRepositoryFake(),
            autenticacaoRepository,
            new PasswordHasherFake(),
            new TokenServiceFake());

        await service.EncerrarSessaoAsync(usuarioId, sessaoId);

        Assert.Equal(1, autenticacaoRepository.ConsultasSessao);
        Assert.Equal(1, autenticacaoRepository.SessoesEncerradas);
        Assert.Equal(sessaoId, autenticacaoRepository.UltimaSessaoEncerrada);
        Assert.Equal("LOGOUT_USUARIO", autenticacaoRepository.UltimoMotivoEncerramento);
    }

    [Fact]
    public async Task EncerrarSessaoAsync_ComSessaoDeOutroUsuario_NaoDeveEncerrarSessao()
    {
        var usuarioId = Guid.NewGuid();
        var outroUsuarioId = Guid.NewGuid();
        var sessaoId = Guid.NewGuid();

        var sessao = CriarSessao(outroUsuarioId, sessaoId);

        var autenticacaoRepository = new AutenticacaoRepositoryFake
        {
            SessaoConfigurada = sessao
        };

        var service = CriarService(
            new UsuarioRepositoryFake(),
            autenticacaoRepository,
            new PasswordHasherFake(),
            new TokenServiceFake());

        await service.EncerrarSessaoAsync(usuarioId, sessaoId);

        Assert.Equal(1, autenticacaoRepository.ConsultasSessao);
        Assert.Equal(0, autenticacaoRepository.SessoesEncerradas);
    }

    [Fact]
    public async Task EncerrarTodasSessoesAsync_DeveEncerrarTodasAsSessoesDoUsuario()
    {
        var usuarioId = Guid.NewGuid();

        var autenticacaoRepository = new AutenticacaoRepositoryFake();

        var service = CriarService(
            new UsuarioRepositoryFake(),
            autenticacaoRepository,
            new PasswordHasherFake(),
            new TokenServiceFake());

        await service.EncerrarTodasSessoesAsync(usuarioId);

        Assert.Equal(1, autenticacaoRepository.TodasSessoesEncerradas);
        Assert.Equal(usuarioId, autenticacaoRepository.UltimoUsuarioEncerrado);
        Assert.Equal(
            "LOGOUT_TODOS_DISPOSITIVOS",
            autenticacaoRepository.UltimoMotivoEncerramentoTodasSessoes);
    }

    [Fact]
    public async Task EncerrarTodasSessoesAsync_ComUsuarioIdVazio_DeveLancarExcecao()
    {
        var autenticacaoRepository = new AutenticacaoRepositoryFake();

        var service = CriarService(
            new UsuarioRepositoryFake(),
            autenticacaoRepository,
            new PasswordHasherFake(),
            new TokenServiceFake());

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.EncerrarTodasSessoesAsync(Guid.Empty));

        Assert.Equal(0, autenticacaoRepository.TodasSessoesEncerradas);
    }

    // ============================================================
    // Métodos auxiliares
    // ============================================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_DeveRespeitarConfirmacaoTransacional(bool confirmar)
    {
        var usuario = CriarUsuarioAtivo();
        var usuarios = new UsuarioRepositoryFake(usuario);
        var autenticacao = new AutenticacaoRepositoryFake { ConfirmarLogin = confirmar };
        var service = CriarService(usuarios, autenticacao,
            new PasswordHasherFake { SenhaCorreta = true }, new TokenServiceFake());
        var resultado = await service.AutenticarAsync(
            new AutenticarUsuarioRequest(usuario.Email, "SenhaCorreta123!"), null, null);
        Assert.Equal(confirmar, resultado.Sucesso);
        Assert.Equal(CredencialAutenticacao.Obter(usuario, usuario.Credencial!), autenticacao.OriginalRecebido);
        Assert.Equal(confirmar ? 1 : 0, autenticacao.SessoesCriadas);
        if (!confirmar) { Assert.Null(resultado.AccessToken); Assert.Null(resultado.RefreshToken); }
    }

    [Theory]
    [InlineData(ResultadoVerificacaoHash.SenhaDiferente, 1)]
    [InlineData(ResultadoVerificacaoHash.AlgoritmoNaoSuportado, 0)]
    [InlineData(ResultadoVerificacaoHash.DadosHashInvalidos, 0)]
    [InlineData((ResultadoVerificacaoHash)99, 0)]
    public async Task Login_DeveRegistrarSomenteSenhaDiferente(ResultadoVerificacaoHash verificacao, int falhas)
    {
        var usuario = CriarUsuarioAtivo();
        var usuarios = new UsuarioRepositoryFake(usuario);
        var autenticacao = new AutenticacaoRepositoryFake();
        var service = CriarService(usuarios, autenticacao,
            new PasswordHasherFake { ResultadoDetalhado = verificacao }, new TokenServiceFake());
        var resultado = await service.AutenticarAsync(new AutenticarUsuarioRequest(usuario.Email, "SenhaTeste123!"), null, null);
        Assert.False(resultado.Sucesso);
        Assert.Equal("AUTENTICACAO_INVALIDA", resultado.Codigo);
        Assert.Null(resultado.AccessToken);
        Assert.Null(resultado.RefreshToken);
        Assert.Equal(0, autenticacao.SessoesCriadas);
        Assert.Equal(falhas, usuarios.FalhasRegistradas);
        if (falhas == 1)
            Assert.Equal(CredencialAutenticacao.Obter(usuario, usuario.Credencial!), usuarios.FalhaOriginal);
        else
            Assert.Null(usuarios.FalhaOriginal);
    }

    private static AutenticacaoService CriarService(
        IUsuarioRepository usuarioRepository,
        IAutenticacaoRepository autenticacaoRepository,
        IPasswordHasher passwordHasher,
        ITokenService tokenService)
    {
        return new AutenticacaoService(
            usuarioRepository,
            autenticacaoRepository,
            passwordHasher,
            tokenService,
            new ParametrosSegurancaFake().Criar());
    }

    private static Usuario CriarUsuarioAtivo()
    {
        var agora = DateTime.UtcNow;

        var usuario = Usuario.Criar(
            nome: "Usuario",
            sobrenome: "Teste",
            email: "usuario@teste.com",
            emailNormalizado: "USUARIO@TESTE.COM",
            dataNascimento: new DateOnly(1990, 1, 1),
            versaoTermos: "1.0",
            dataAceiteTermos: agora,
            versaoPrivacidade: "1.0",
            dataAceitePrivacidade: agora,
            passwordHash: "hash-ficticio",
            algoritmoHash: "PBKDF2-HMAC-SHA256",
            parametrosHash: "{}");

        usuario.ConfirmarEmail();

        return usuario;
    }

    private static Sessao CriarSessao(Guid usuarioId, Guid sessaoId)
    {
        return Sessao.Criar(
            usuarioId: usuarioId,
            dispositivoId: null,
            enderecoIP: "127.0.0.1",
            userAgent: "Teste automatizado",
            dataExpiracao: DateTime.UtcNow.AddDays(30));
    }

    // ============================================================
    // Fakes
    // ============================================================

    private sealed class UsuarioRepositoryFake : IUsuarioRepository
    {
        private readonly Usuario? _usuarioRetornado;

        public int ConsultasPorEmail { get; private set; }
        public int FalhasRegistradas { get; private set; }
        public CredencialAutenticacao? FalhaOriginal { get; private set; }
        public Task<DateTime?> RegistrarFalhaLoginAsync(CredencialAutenticacao original,
            short limiteTentativas, int duracaoBloqueioMinutos, CancellationToken cancellationToken = default)
        {
            FalhaOriginal = original;
            return RegistrarFalhaLoginAsync(original.UsuarioId, limiteTentativas, duracaoBloqueioMinutos, cancellationToken);
        }

        public short LimiteTentativasRecebido { get; private set; }
        public int DuracaoBloqueioRecebida { get; private set; }

        public bool PermitirLoginBemSucedido { get; set; }

        public UsuarioRepositoryFake(Usuario? usuarioRetornado = null)
        {
            _usuarioRetornado = usuarioRetornado;
        }

        public Task<Usuario?> ObterPorIdAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_usuarioRetornado);
        }

        public Task<Usuario?> ObterPorEmailNormalizadoAsync(
            string emailNormalizado,
            CancellationToken cancellationToken = default)
        {
            ConsultasPorEmail++;
            return Task.FromResult(_usuarioRetornado);
        }

        public Task<bool> EmailExisteAsync(
            string emailNormalizado,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AdicionarAsync(
            Usuario usuario,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SalvarAlteracoesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<DateTime?> RegistrarFalhaLoginAsync(
            Guid usuarioId,
            short limiteTentativas,
            int duracaoBloqueioMinutos,
            CancellationToken cancellationToken = default)
        {
            FalhasRegistradas++;

            LimiteTentativasRecebido = limiteTentativas;
            DuracaoBloqueioRecebida = duracaoBloqueioMinutos;

            return Task.FromResult<DateTime?>(
                DateTime.UtcNow.AddMinutes(duracaoBloqueioMinutos));
        }

        public Task<bool> RegistrarLoginBemSucedidoAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(PermitirLoginBemSucedido);
        }
    }

    private sealed class AutenticacaoRepositoryFake : IAutenticacaoRepository
    {
        public int SessoesCriadas { get; private set; }
        public bool ConfirmarLogin { get; set; } = true;
        public CredencialAutenticacao? OriginalRecebido { get; private set; }
        public Task<bool> ConfirmarLoginAsync(CredencialAutenticacao original, Sessao sessao,
            TokenAtualizacao tokenAtualizacao, CancellationToken cancellationToken = default)
        {
            OriginalRecebido = original;
            if (ConfirmarLogin) SessoesCriadas++;
            return Task.FromResult(ConfirmarLogin);
        }
        public int TentativasRotacaoToken { get; private set; }

        public int ConsultasSessao { get; private set; }
        public int SessoesEncerradas { get; private set; }
        public int TodasSessoesEncerradas { get; private set; }

        public Guid? UltimaSessaoEncerrada { get; private set; }
        public Guid? UltimoUsuarioEncerrado { get; private set; }

        public string? UltimoMotivoEncerramento { get; private set; }
        public string? UltimoMotivoEncerramentoTodasSessoes { get; private set; }

        public Sessao? SessaoConfigurada { get; set; }

        public RotacaoTokenResultado ResultadoRotacaoConfigurado { get; set; } =
            new(ResultadoRotacaoToken.TokenInvalido);

        public Task CriarSessaoAsync(
            Sessao sessao,
            TokenAtualizacao tokenAtualizacao,
            CancellationToken cancellationToken = default)
        {
            SessoesCriadas++;
            return Task.CompletedTask;
        }

        public Task<Sessao?> ObterSessaoPorIdAsync(
            Guid sessaoId,
            CancellationToken cancellationToken = default)
        {
            ConsultasSessao++;
            return Task.FromResult(SessaoConfigurada);
        }

        public Task<Sessao?> ObterSessaoAtivaPorIdAsync(
            Guid sessaoId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Sessao?>(null);
        }

        public Task EncerrarSessaoAsync(
            Guid sessaoId,
            string motivo,
            CancellationToken cancellationToken = default)
        {
            SessoesEncerradas++;
            UltimaSessaoEncerrada = sessaoId;
            UltimoMotivoEncerramento = motivo;

            return Task.CompletedTask;
        }

        public Task EncerrarTodasSessoesAsync(
            Guid usuarioId,
            string motivo,
            CancellationToken cancellationToken = default)
        {
            TodasSessoesEncerradas++;
            UltimoUsuarioEncerrado = usuarioId;
            UltimoMotivoEncerramentoTodasSessoes = motivo;

            return Task.CompletedTask;
        }

        public Task<RotacaoTokenResultado> RotacionarTokenAsync(
            byte[] hashTokenAtual,
            byte[] novoHashToken,
            DateTime novaDataExpiracao,
            CancellationToken cancellationToken = default)
        {
            TentativasRotacaoToken++;

            return Task.FromResult(ResultadoRotacaoConfigurado);
        }
    }

    private sealed class PasswordHasherFake : IPasswordHasher
    {
        public bool SenhaCorreta { get; set; }
        public ResultadoVerificacaoHash? ResultadoDetalhado { get; set; }
        public ResultadoVerificacaoHash VerificarSenhaDetalhada(string senha, string passwordHash,
            string algoritmoHash, string? parametrosHash)
        {
            QuantidadeVerificacoes++;
            return ResultadoDetalhado ?? (SenhaCorreta ? ResultadoVerificacaoHash.SenhaCorrespondente : ResultadoVerificacaoHash.SenhaDiferente);
        }

        public int QuantidadeVerificacoes { get; private set; }

        public PasswordHashResult GerarHash(string senha)
        {
            return new PasswordHashResult(
                "hash-ficticio",
                "PBKDF2-HMAC-SHA256",
                "{}");
        }

        public bool VerificarSenha(
            string senha,
            string passwordHash,
            string algoritmoHash,
            string? parametrosHash)
        {
            QuantidadeVerificacoes++;
            return SenhaCorreta;
        }
    }

    private sealed class TokenServiceFake : ITokenService
    {
        public TokenAcessoGerado GerarTokenAcesso(
            Guid usuarioId,
            Guid sessaoId,
            bool exigeTrocaSenha)
        {
            return new TokenAcessoGerado(
                "access-token-ficticio",
                DateTime.UtcNow.AddMinutes(15));
        }

        public RefreshTokenGerado GerarRefreshToken()
        {
            return new RefreshTokenGerado(
                "refresh-token-ficticio",
                new byte[32]);
        }

        public byte[] CalcularHashRefreshToken(string token)
        {
            return new byte[32];
        }
    }
}
