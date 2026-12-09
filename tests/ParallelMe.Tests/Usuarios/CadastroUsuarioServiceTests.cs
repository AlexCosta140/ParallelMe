using System.Reflection;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Tests.Usuarios;

public class CadastroUsuarioServiceTests
{
    [Fact]
    public async Task CadastrarAsync_ComDadosValidos_DeveCadastrarUsuarioERegistrarAceites()
    {
        var politicas = CriarPoliticasValidas();

        var usuarioRepository = new UsuarioRepositoryFake();
        var politicaRepository = new PoliticaRepositoryFake(politicas);
        var passwordHasher = new PasswordHasherFake();

        var service = CriarService(
            usuarioRepository,
            politicaRepository,
            passwordHasher);

        var request = CriarRequest(politicas);

        var resultado = await service.CadastrarAsync(request);

        Assert.Equal(
            CadastrarUsuarioResponse.MensagemPadrao,
            resultado.Mensagem);

        Assert.NotNull(usuarioRepository.UsuarioAdicionado);
        Assert.Equal(1, usuarioRepository.QuantidadeSalvamentos);

        Assert.Equal(2, politicaRepository.AceitesAdicionados.Count);

        Assert.All(
            politicaRepository.AceitesAdicionados,
            aceite => Assert.True(aceite.Aceito));

        Assert.Equal(1, passwordHasher.QuantidadeHashesGerados);

        Assert.Equal(
            0,
            usuarioRepository.QuantidadeConsultasEmailExistente);
    }

    [Fact]
    public async Task CadastrarAsync_ComEmailInvalido_DeveLancarDadosInvalidosException()
    {
        var politicas = CriarPoliticasValidas();

        var usuarioRepository = new UsuarioRepositoryFake();
        var politicaRepository = new PoliticaRepositoryFake(politicas);
        var passwordHasher = new PasswordHasherFake();

        var service = CriarService(
            usuarioRepository,
            politicaRepository,
            passwordHasher);

        var request = CriarRequest(politicas) with
        {
            Email = "email-invalido"
        };

        await Assert.ThrowsAsync<DadosInvalidosException>(
            () => service.CadastrarAsync(request));

        Assert.Null(usuarioRepository.UsuarioAdicionado);
        Assert.Equal(0, usuarioRepository.QuantidadeSalvamentos);
        Assert.Equal(0, passwordHasher.QuantidadeHashesGerados);
    }

    [Fact]
    public async Task CadastrarAsync_SemPoliticasObrigatorias_DeveLancarExcecao()
    {
        var usuarioRepository = new UsuarioRepositoryFake();
        var politicaRepository = new PoliticaRepositoryFake([]);
        var passwordHasher = new PasswordHasherFake();

        var service = CriarService(
            usuarioRepository,
            politicaRepository,
            passwordHasher);

        var request = CriarRequest(CriarPoliticasValidas());

        await Assert.ThrowsAsync<PoliticasObrigatoriasIndisponiveisException>(
            () => service.CadastrarAsync(request));

        Assert.Null(usuarioRepository.UsuarioAdicionado);
        Assert.Equal(0, usuarioRepository.QuantidadeSalvamentos);
        Assert.Equal(0, passwordHasher.QuantidadeHashesGerados);
    }

    [Fact]
    public async Task CadastrarAsync_SemAceitarTodasAsPoliticas_DeveLancarDadosInvalidosException()
    {
        var politicas = CriarPoliticasValidas();

        var usuarioRepository = new UsuarioRepositoryFake();
        var politicaRepository = new PoliticaRepositoryFake(politicas);
        var passwordHasher = new PasswordHasherFake();

        var service = CriarService(
            usuarioRepository,
            politicaRepository,
            passwordHasher);

        var request = CriarRequest(politicas) with
        {
            PoliticasAceitas = new[] { politicas[0].PoliticaPrivacidadeId }
        };

        await Assert.ThrowsAsync<DadosInvalidosException>(
            () => service.CadastrarAsync(request));

        Assert.Null(usuarioRepository.UsuarioAdicionado);
        Assert.Equal(0, usuarioRepository.QuantidadeSalvamentos);
        Assert.Equal(0, passwordHasher.QuantidadeHashesGerados);
    }

    [Fact]
    public async Task CadastrarAsync_NaoDeveConsultarPreviamenteSeEmailExiste()
    {
        var politicas = CriarPoliticasValidas();

        var usuarioRepository = new UsuarioRepositoryFake
        {
            EmailJaExiste = true
        };

        var politicaRepository = new PoliticaRepositoryFake(politicas);
        var passwordHasher = new PasswordHasherFake();

        var service = CriarService(
            usuarioRepository,
            politicaRepository,
            passwordHasher);

        var request = CriarRequest(politicas);

        await service.CadastrarAsync(request);

        Assert.Equal(
            0,
            usuarioRepository.QuantidadeConsultasEmailExistente);

        Assert.NotNull(usuarioRepository.UsuarioAdicionado);
        Assert.Equal(1, usuarioRepository.QuantidadeSalvamentos);
    }

    private sealed class ParametrosIdadeFake : ParallelMe.Application.Abstractions.Admin.IParametroSistemaService
    {
        public Task<ParallelMe.Application.DTOs.Admin.ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default)
            => Task.FromResult(new ParallelMe.Application.DTOs.Admin.ParametrosSistema([new ParallelMe.Application.DTOs.Admin.ParametroSistemaLeitura(ValidacaoDadosPessoais.ChaveIdadeMinima, "INTEIRO", "18", true)]));
    }
    [Fact]
    public async Task CadastroMenorDeIdade_Recusado()
    {
        var politicas = CriarPoliticasValidas();
        var repo = new UsuarioRepositoryFake();
        var hash = new PasswordHasherFake();
        var service = CriarService(repo, new PoliticaRepositoryFake(politicas), hash);
        await Assert.ThrowsAsync<DadosInvalidosException>(() => service.CadastrarAsync(CriarRequest(politicas) with { DataNascimento = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-17) }));
        Assert.Null(repo.UsuarioAdicionado);
        Assert.Equal(0, hash.QuantidadeHashesGerados);
    }

    private static CadastroUsuarioService CriarService(
        IUsuarioRepository usuarioRepository,
        IPoliticaPrivacidadeRepository politicaRepository,
        IPasswordHasher passwordHasher)
    {
        return new CadastroUsuarioService(
            usuarioRepository,
            politicaRepository,
            passwordHasher,
            new ParallelMe.Application.Services.Seguranca.PoliticaSenhaService(new VerificadorFake(), new ParallelMe.Tests.Seguranca.ParametrosSegurancaFake().Criar()), new ValidacaoDadosPessoais(new ParametrosIdadeFake()));
    }

    private sealed class VerificadorFake : IVerificadorSenhaComprometida
    {
        public Task<ResultadoVerificacaoSenha> VerificarAsync(string senha, int timeoutSegundos, CancellationToken cancellationToken = default)
            => Task.FromResult(ResultadoVerificacaoSenha.NaoEncontrada);
    }

    private static CadastrarUsuarioRequest CriarRequest(
        IReadOnlyList<PoliticaPrivacidade> politicas)
    {
        return new CadastrarUsuarioRequest(
            Nome: "João",
            Sobrenome: "Silva",
            Email: "joao.teste@example.com",
            DataNascimento: new DateOnly(1990, 5, 10),
            Senha: "SenhaForte123!",
            PoliticasAceitas: politicas
                .Select(p => p.PoliticaPrivacidadeId)
                .ToArray(),
            Origem: "WEB",
            VersaoAplicativo: "1.0.0");
    }

    private static List<PoliticaPrivacidade> CriarPoliticasValidas()
    {
        return
        [
            CriarPolitica(
                TiposPolitica.TermosUso,
                "TERMOS-001",
                "1.0",
                "Termos de Uso"),

            CriarPolitica(
                TiposPolitica.PoliticaPrivacidade,
                "PRIV-001",
                "1.0",
                "Política de Privacidade")
        ];
    }

    private static PoliticaPrivacidade CriarPolitica(
        string tipo,
        string codigo,
        string versao,
        string titulo)
    {
        const string conteudo = "Conteúdo de teste da política.";

        var politica = (PoliticaPrivacidade)
            Activator.CreateInstance(
                typeof(PoliticaPrivacidade),
                nonPublic: true)!;

        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.PoliticaPrivacidadeId), Guid.NewGuid());
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.TipoPolitica), tipo);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.Codigo), codigo);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.Versao), versao);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.Titulo), titulo);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.Conteudo), conteudo);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.ConteudoHash), null);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.Obrigatoria), true);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.Ativa), true);
        DefinirPropriedade(politica, nameof(PoliticaPrivacidade.DataCriacao), DateTime.UtcNow);

        return politica;
    }

    private static void DefinirPropriedade(
        object objeto,
        string nome,
        object? valor)
    {
        var propriedade = objeto.GetType().GetProperty(
            nome,
            BindingFlags.Instance | BindingFlags.Public);

        Assert.NotNull(propriedade);

        propriedade!.SetValue(objeto, valor);
    }

    private sealed class UsuarioRepositoryFake : IUsuarioRepository
    {
        public Usuario? UsuarioAdicionado { get; private set; }

        public int QuantidadeSalvamentos { get; private set; }

        public int QuantidadeConsultasEmailExistente { get; private set; }

        public bool EmailJaExiste { get; set; }

        public Task<Usuario?> ObterPorIdAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Usuario?>(null);

        public Task<Usuario?> ObterPorEmailNormalizadoAsync(
            string emailNormalizado,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Usuario?>(null);

        public Task<bool> EmailExisteAsync(
            string emailNormalizado,
            CancellationToken cancellationToken = default)
        {
            QuantidadeConsultasEmailExistente++;
            return Task.FromResult(EmailJaExiste);
        }

        public Task AdicionarAsync(
            Usuario usuario,
            CancellationToken cancellationToken = default)
        {
            UsuarioAdicionado = usuario;
            return Task.CompletedTask;
        }

        public Task SalvarAlteracoesAsync(
            CancellationToken cancellationToken = default)
        {
            QuantidadeSalvamentos++;
            return Task.CompletedTask;
        }

        public Task<DateTime?> RegistrarFalhaLoginAsync(
            Guid usuarioId,
            short limiteTentativas,
            int duracaoBloqueioMinutos,
            CancellationToken cancellationToken = default)
            => Task.FromResult<DateTime?>(null);

        public Task<bool> RegistrarLoginBemSucedidoAsync(
            Guid usuarioId,
            CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    private sealed class PoliticaRepositoryFake(
        IReadOnlyList<PoliticaPrivacidade> politicas)
        : IPoliticaPrivacidadeRepository
    {
        public List<AceitePolitica> AceitesAdicionados { get; } = [];

        public Task<IReadOnlyList<PoliticaPrivacidade>>
            ObterObrigatoriasVigentesAsync(
                DateTime dataReferenciaUtc,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult(politicas);
        }

        public Task AdicionarAceiteAsync(
            AceitePolitica aceite,
            CancellationToken cancellationToken = default)
        {
            AceitesAdicionados.Add(aceite);
            return Task.CompletedTask;
        }
    }

    private sealed class PasswordHasherFake : IPasswordHasher
    {
        public int QuantidadeHashesGerados { get; private set; }

        public PasswordHashResult GerarHash(string senha)
        {
            QuantidadeHashesGerados++;

            return new PasswordHashResult(
                "hash-de-teste",
                "TESTE",
                "{}");
        }

        public bool VerificarSenha(
            string senha,
            string passwordHash,
            string algoritmoHash,
            string? parametrosHash)
        {
            return true;
        }
    }
}
