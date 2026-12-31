using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using ParallelMe.Application.Abstractions.Privacidade;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Privacidade;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Application.Services.Usuarios;

public class CadastroUsuarioService : ICadastroUsuarioService
{
    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IPoliticaPrivacidadeRepository _politicaRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IPoliticaSenhaService _politicaSenha;
    private readonly ValidacaoDadosPessoais _validacao;

    public CadastroUsuarioService(
        IUsuarioRepository usuarioRepository,
        IPoliticaPrivacidadeRepository politicaRepository,
        IPasswordHasher passwordHasher,
        IPoliticaSenhaService politicaSenha, ValidacaoDadosPessoais validacao)
    {
        _usuarioRepository = usuarioRepository;
        _politicaRepository = politicaRepository;
        _passwordHasher = passwordHasher;
        _politicaSenha = politicaSenha;
        _validacao = validacao;
    }

    public async Task<CadastrarUsuarioResponse> CadastrarAsync(
        CadastrarUsuarioRequest request,
        CancellationToken cancellationToken = default)
    {
        await CriarContaAsync(request, cancellationToken);
        return new CadastrarUsuarioResponse(CadastrarUsuarioResponse.MensagemPadrao);
    }

    public async Task<Guid> CriarContaAsync(CadastrarUsuarioRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidarDados(request);
        await _validacao.ValidarAsync(request.Nome, request.Sobrenome, request.DataNascimento, cancellationToken: cancellationToken);

        var email = request.Email.Trim();

        string emailNormalizado;

        try
        {
            var endereco = new MailAddress(email);

            if (!string.Equals(
                    endereco.Address,
                    email,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException();
            }

            emailNormalizado = email.ToUpperInvariant();
        }
        catch (FormatException)
        {
            throw new DadosInvalidosException("O e-mail informado é inválido.");
            
        }

        var agora = DateTime.UtcNow;

        var politicas = await _politicaRepository
            .ObterObrigatoriasVigentesAsync(
                agora,
                cancellationToken);

        if (politicas.Count == 0)
        {
            throw new PoliticasObrigatoriasIndisponiveisException(
                "Não existem políticas obrigatórias vigentes cadastradas.");
        }

        var termos = ObterPoliticaUnica(
            politicas,
            TiposPolitica.TermosUso);

        var privacidade = ObterPoliticaUnica(
            politicas,
            TiposPolitica.PoliticaPrivacidade);

        ValidarPoliticasAceitas(request, politicas);

        await _politicaSenha.ValidarAsync(request.Senha, cancellationToken);

        var hashSenha = _passwordHasher.GerarHash(request.Senha);

        var usuario = Usuario.Criar(
            nome: request.Nome.Trim(),
            sobrenome: request.Sobrenome.Trim(),
            email: email,
            emailNormalizado: emailNormalizado,
            dataNascimento: request.DataNascimento,
            versaoTermos: termos.Versao,
            dataAceiteTermos: agora,
            versaoPrivacidade: privacidade.Versao,
            dataAceitePrivacidade: agora,
            passwordHash: hashSenha.PasswordHash,
            algoritmoHash: hashSenha.AlgoritmoHash,
            parametrosHash: hashSenha.ParametrosHash);

        await _usuarioRepository.AdicionarAsync(
            usuario,
            cancellationToken);

        foreach (var politica in politicas)
        {
            var hashConteudo = CalcularHashConteudo(politica);

            var aceite = AceitePolitica.Registrar(
                usuarioId: usuario.UsuarioId,
                politicaPrivacidadeId: politica.PoliticaPrivacidadeId,
                aceito: true,
                origem: "CADASTRO",
                versaoAplicativo: request.VersaoAplicativo?.Trim(),
                textoApresentadoHash: hashConteudo,
                enderecoIPHash: null);

            await _politicaRepository.AdicionarAceiteAsync(
                aceite,
                cancellationToken);
        }

        await _usuarioRepository.SalvarAlteracoesAsync(
            cancellationToken);

        return usuario.UsuarioId;
    }

    private static void ValidarDados(
        CadastrarUsuarioRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Nome))
            throw new DadosInvalidosException("O nome é obrigatório.");

        if (string.IsNullOrWhiteSpace(request.Sobrenome))
            throw new DadosInvalidosException("O sobrenome é obrigatório.");

        if (string.IsNullOrWhiteSpace(request.Email))
            throw new DadosInvalidosException("O e-mail é obrigatório.");

        if (request.Email.Length > 320)
            throw new DadosInvalidosException("O e-mail excede o tamanho permitido.");

        if (string.IsNullOrWhiteSpace(request.Senha))
            throw new DadosInvalidosException("A senha é obrigatória.");

        if (request.DataNascimento == default ||
            request.DataNascimento > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            throw new DadosInvalidosException("A data de nascimento é inválida.");
        }

        if (string.IsNullOrWhiteSpace(request.Origem))
            throw new DadosInvalidosException("A origem do cadastro é obrigatória.");

        if (request.Origem.Trim().Length > 30)
            throw new DadosInvalidosException("A origem deve ter no máximo 30 caracteres.");

        if (request.VersaoAplicativo?.Trim().Length > 40)
            throw new DadosInvalidosException("A versão do aplicativo deve ter no máximo 40 caracteres.");

        if (request.PoliticasAceitas is null ||
            request.PoliticasAceitas.Count == 0)
        {
            throw new DadosInvalidosException("É necessário informar os documentos aceitos.");
        }

        if (request.PoliticasAceitas.Any(id => id == Guid.Empty))
        {
            throw new DadosInvalidosException("Foi informado um identificador de política inválido.");
        }

        if (request.PoliticasAceitas.Distinct().Count() !=
            request.PoliticasAceitas.Count)
        {
            throw new DadosInvalidosException("Existem documentos repetidos na lista de aceites.");
        }
    }

    private static PoliticaPrivacidade ObterPoliticaUnica(
        IReadOnlyList<PoliticaPrivacidade> politicas,
        string tipoPolitica)
    {
        var encontradas = politicas
            .Where(p => p.TipoPolitica == tipoPolitica)
            .ToList();

        if (encontradas.Count != 1)
        {
            throw new PoliticasObrigatoriasIndisponiveisException(
                $"Deve existir exatamente uma política obrigatória vigente " +
                $"do tipo '{tipoPolitica}'.");
        }

        return encontradas[0];
    }

    private static void ValidarPoliticasAceitas(
        CadastrarUsuarioRequest request,
        IReadOnlyList<PoliticaPrivacidade> politicas)
    {
        var idsObrigatorios = politicas
            .Select(p => p.PoliticaPrivacidadeId)
            .ToHashSet();

        var idsInformados = request.PoliticasAceitas.ToHashSet();

        if (!idsObrigatorios.SetEquals(idsInformados))
        {
            throw new DadosInvalidosException("O usuário precisa aceitar todas as políticas obrigatórias vigentes.");
        }
    }

    private static byte[] CalcularHashConteudo(
        PoliticaPrivacidade politica)
    {
        var hashCalculado = SHA256.HashData(
            Encoding.UTF8.GetBytes(politica.Conteudo));

        if (politica.ConteudoHash is not null)
        {
            if (politica.ConteudoHash.Length != 32 ||
                !CryptographicOperations.FixedTimeEquals(
                    politica.ConteudoHash,
                    hashCalculado))
            {
                throw new InvalidOperationException(
                    $"O conteúdo da política '{politica.Codigo}' " +
                    "não corresponde ao hash cadastrado.");
            }
        }

        return hashCalculado;
    }
}
