using System.Net.Mail;
using System.Security.Cryptography;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Domain.Entities.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Application.Services.Admin;

namespace ParallelMe.Application.Services.Seguranca;

public sealed class AutenticacaoService : IAutenticacaoService
{
    private const string CodigoFalha = "AUTENTICACAO_INVALIDA";
    private const string MensagemFalha = "E-mail ou senha inválidos.";

    private readonly IUsuarioRepository _usuarioRepository;
    private readonly IAutenticacaoRepository _autenticacaoRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly ConfiguracoesSeguranca _configuracoes;

    private static readonly object BloqueioHashFicticio = new();

    private static PasswordHashResult? _hashFicticio;

    public AutenticacaoService(
        IUsuarioRepository usuarioRepository,
        IAutenticacaoRepository autenticacaoRepository,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        ConfiguracoesSeguranca configuracoes)
    {
        _usuarioRepository = usuarioRepository;
        _autenticacaoRepository = autenticacaoRepository;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _configuracoes = configuracoes;
    }
    
    

    public async Task<AutenticarUsuarioResponse> AutenticarAsync(
        AutenticarUsuarioRequest request,
        string? enderecoIP,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrEmpty(request.Senha) ||
            request.Email.Length > 320)
        {
            ExecutarVerificacaoFicticia(request.Senha ?? string.Empty);

            return FalhaAutenticacao();
        }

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
            ExecutarVerificacaoFicticia(request.Senha);

            return FalhaAutenticacao();
        }

        var politicaLogin = await _configuracoes.ObterLoginAsync(cancellationToken);
        var usuario = await _usuarioRepository
            .ObterPorEmailNormalizadoAsync(
                emailNormalizado,
                cancellationToken);

        if (usuario is null)
        {
            ExecutarVerificacaoFicticia(request.Senha);

            return FalhaAutenticacao();
        }

        var agora = DateTime.UtcNow;

        var contaPodeAutenticar =
            usuario.StatusConta == StatusContaEnum.Ativa &&
            usuario.EmailConfirmado &&
            (usuario.BloqueadoAte == null ||
             usuario.BloqueadoAte <= agora);

        if (!contaPodeAutenticar || usuario.Credencial is null)
        {
            ExecutarVerificacaoFicticia(request.Senha);

            return FalhaAutenticacao();
        }

        var credencial = usuario.Credencial;

        var original = CredencialAutenticacao.Obter(usuario, credencial);

        var resultadoSenha = _passwordHasher.VerificarSenhaDetalhada(
            request.Senha,
            credencial.PasswordHash,
            credencial.AlgoritmoHash,
            credencial.ParametrosHash);

        if (resultadoSenha != ResultadoVerificacaoHash.SenhaCorrespondente)
        {
            if (resultadoSenha == ResultadoVerificacaoHash.SenhaDiferente)
                await _usuarioRepository.RegistrarFalhaLoginAsync(
                    original, politicaLogin.MaxFalhas, politicaLogin.BloqueioMinutos, cancellationToken);
            else
                ExecutarVerificacaoFicticia(request.Senha);

            return FalhaAutenticacao();
        }

        var exigeTrocaSenha = credencial.ExigirTrocaSenha;

        var expiracaoSessao = DateTime.UtcNow
            .AddDays(politicaLogin.DuracaoSessaoDias);

        var ipRegistrado = enderecoIP;

        if (ipRegistrado?.Length > 45)
            ipRegistrado = null;

        var agenteRegistrado = userAgent;

        if (agenteRegistrado?.Length > 1000)
            agenteRegistrado = agenteRegistrado[..1000];

        var sessao = Sessao.Criar(
            usuarioId: usuario.UsuarioId,
            dispositivoId: null,
            enderecoIP: ipRegistrado,
            userAgent: agenteRegistrado,
            dataExpiracao: expiracaoSessao);

        var refreshToken = _tokenService.GerarRefreshToken();

        var entidadeRefreshToken = TokenAtualizacao.Criar(
            sessaoId: sessao.SessaoId,
            hashToken: refreshToken.Hash,
            dataExpiracao: sessao.DataExpiracao);

        var login = await _autenticacaoRepository.ConfirmarLoginComFatorAsync(
            original, sessao, entidadeRefreshToken, request.SegundoFator, cancellationToken);
        if (login == ResultadoConfirmacaoLogin.FatorObrigatorio)
            return FalhaAutenticacao() with { Codigo = "SEGUNDO_FATOR_OBRIGATORIO", Mensagem = "Informe o segundo fator." };
        if (login == ResultadoConfirmacaoLogin.FatorInvalido)
            await _usuarioRepository.RegistrarFalhaLoginAsync(
                original, politicaLogin.MaxFalhas, politicaLogin.BloqueioMinutos, cancellationToken);
        if (login != ResultadoConfirmacaoLogin.Sucesso)
            return FalhaAutenticacao();

        var accessToken = _tokenService.GerarTokenAcesso(
            usuarioId: usuario.UsuarioId,
            sessaoId: sessao.SessaoId,
            exigeTrocaSenha: exigeTrocaSenha);

        return new AutenticarUsuarioResponse(
            Sucesso: true,
            Codigo: exigeTrocaSenha
                ? "TROCA_SENHA_OBRIGATORIA"
                : "AUTENTICADO",
            Mensagem: exigeTrocaSenha
                ? "É necessário alterar sua senha antes de continuar."
                : "Autenticação realizada com sucesso.",
            AccessToken: accessToken.Token,
            RefreshToken: refreshToken.Token,
            AccessTokenExpiraEm: accessToken.ExpiraEm,
            ExigeTrocaSenha: exigeTrocaSenha);
    }

    private void ExecutarVerificacaoFicticia(string senha)
    {
        var hash = ObterHashFicticio();

        _passwordHasher.VerificarSenha(
            senha,
            hash.PasswordHash,
            hash.AlgoritmoHash,
            hash.ParametrosHash);
    }

    private PasswordHashResult ObterHashFicticio()
    {
        if (_hashFicticio is not null)
            return _hashFicticio;

        lock (BloqueioHashFicticio)
        {
            if (_hashFicticio is null)
            {
                var senhaAleatoria = Convert.ToBase64String(
                    RandomNumberGenerator.GetBytes(32));

                _hashFicticio = _passwordHasher.GerarHash(
                    senhaAleatoria);
            }

            return _hashFicticio;
        }
    }

    private static AutenticarUsuarioResponse FalhaAutenticacao()
    {
        return new AutenticarUsuarioResponse(
            Sucesso: false,
            Codigo: CodigoFalha,
            Mensagem: MensagemFalha,
            AccessToken: null,
            RefreshToken: null,
            AccessTokenExpiraEm: null,
            ExigeTrocaSenha: false);
    }
    
        
    
    public async Task<RenovarTokenResponse> RenovarAsync(
        RenovarTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return FalhaRenovacao();
        }

        byte[] hashTokenAtual;

        try
        {
            hashTokenAtual = _tokenService.CalcularHashRefreshToken(
                request.RefreshToken);
        }
        catch (ArgumentException)
        {
            return FalhaRenovacao();
        }

        var novoRefreshToken = _tokenService.GerarRefreshToken();

        var resultadoRotacao =
            await _autenticacaoRepository.RotacionarTokenAsync(
                hashTokenAtual,
                novoRefreshToken.Hash,
                DateTime.UtcNow.AddDays(GruposParametrosOperacionais.SessaoDias.Maximo),
                cancellationToken);

        if (resultadoRotacao.Resultado != ResultadoRotacaoToken.Sucesso ||
            resultadoRotacao.UsuarioId is null ||
            resultadoRotacao.SessaoId is null ||
            resultadoRotacao.DataExpiracaoSessao is null)
        {
            return FalhaRenovacao();
        }

        // A informação já foi validada e obtida dentro
        // da transação de rotação do Refresh Token.
        var exigeTrocaSenha = resultadoRotacao.ExigirTrocaSenha;

        var accessToken = _tokenService.GerarTokenAcesso(
            resultadoRotacao.UsuarioId.Value,
            resultadoRotacao.SessaoId.Value,
            exigeTrocaSenha);

        return new RenovarTokenResponse(
            Sucesso: true,
            Codigo: exigeTrocaSenha
                ? "TROCA_SENHA_OBRIGATORIA"
                : "TOKEN_RENOVADO",
            Mensagem: exigeTrocaSenha
                ? "É necessário alterar sua senha antes de continuar."
                : "Sessão renovada com sucesso.",
            AccessToken: accessToken.Token,
            RefreshToken: novoRefreshToken.Token,
            AccessTokenExpiraEm: accessToken.ExpiraEm,
            ExigeTrocaSenha: exigeTrocaSenha);
    }

    
    
    public async Task EncerrarSessaoAsync(
        Guid usuarioId,
        Guid sessaoId,
        CancellationToken cancellationToken = default)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException(
                "O identificador do usuário é obrigatório.",
                nameof(usuarioId));

        if (sessaoId == Guid.Empty)
            throw new ArgumentException(
                "O identificador da sessão é obrigatório.",
                nameof(sessaoId));

        var sessao = await _autenticacaoRepository.ObterSessaoPorIdAsync(
            sessaoId,
            cancellationToken);

        // Não permite encerrar uma sessão pertencente a outro usuário.
        // Também não revela se o identificador informado existe.
        if (sessao is null || sessao.UsuarioId != usuarioId)
            return;

        await _autenticacaoRepository.EncerrarSessaoAsync(
            sessaoId,
            "LOGOUT_USUARIO",
            cancellationToken);
    }

    public async Task EncerrarTodasSessoesAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException(
                "O identificador do usuário é obrigatório.",
                nameof(usuarioId));

        await _autenticacaoRepository.EncerrarTodasSessoesAsync(
            usuarioId,
            "LOGOUT_TODOS_DISPOSITIVOS",
            cancellationToken);
    }


    private static RenovarTokenResponse FalhaRenovacao()
    {
        return new RenovarTokenResponse(
            Sucesso: false,
            Codigo: "SESSAO_INVALIDA",
            Mensagem: "Sua sessão expirou ou não é mais válida. Entre novamente.",
            AccessToken: null,
            RefreshToken: null,
            AccessTokenExpiraEm: null,
            ExigeTrocaSenha: false);
    }

}
