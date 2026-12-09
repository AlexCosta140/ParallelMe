using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using apiParallelMe.Configuracoes;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;

namespace apiParallelMe.Services;

public sealed class TokenService : ITokenService
{
    private readonly JwtConfiguracoes _configuracoes;
    private readonly byte[] _chaveSecreta;

    public TokenService(
        IOptions<JwtConfiguracoes> configuracoes,
        IConfiguration configuration)
    {
        _configuracoes = configuracoes.Value;

        var chaveBase64 = configuration["Jwt:SecretKey"];

        if (string.IsNullOrWhiteSpace(chaveBase64))
        {
            throw new InvalidOperationException(
                "A chave secreta JWT não foi configurada.");
        }

        try
        {
            _chaveSecreta = Convert.FromBase64String(chaveBase64);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(
                "A chave secreta JWT não possui um formato Base64 válido.");
        }

        if (_chaveSecreta.Length < 64)
        {
            throw new InvalidOperationException(
                "A chave secreta JWT deve possuir pelo menos 64 bytes.");
        }

        if (_configuracoes.AccessTokenMinutes <= 0)
        {
            throw new InvalidOperationException(
                "A validade do token de acesso deve ser maior que zero.");
        }
    }

    public TokenAcessoGerado GerarTokenAcesso(
        Guid usuarioId,
        Guid sessaoId,
        bool exigeTrocaSenha)
    {
        if (usuarioId == Guid.Empty)
            throw new ArgumentException("Usuário inválido.", nameof(usuarioId));

        if (sessaoId == Guid.Empty)
            throw new ArgumentException("Sessão inválida.", nameof(sessaoId));

        var agora = DateTime.UtcNow;
        var expiracao = agora.AddMinutes(
            _configuracoes.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(
                JwtRegisteredClaimNames.Sub,
                usuarioId.ToString()),

            new(
                JwtRegisteredClaimNames.Sid,
                sessaoId.ToString()),

            new(
                JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString("N")),

            new(
                "pwd_change_only",
                exigeTrocaSenha ? "true" : "false")
        };

        var chave = new SymmetricSecurityKey(_chaveSecreta);

        var credenciais = new SigningCredentials(
            chave,
            SecurityAlgorithms.HmacSha256);

        var descritor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _configuracoes.Issuer,
            Audience = _configuracoes.Audience,
            NotBefore = agora,
            IssuedAt = agora,
            Expires = expiracao,
            SigningCredentials = credenciais
        };

        var manipulador = new JwtSecurityTokenHandler();

        var token = manipulador.CreateToken(descritor);

        var tokenSerializado = manipulador.WriteToken(token);

        return new TokenAcessoGerado(
            tokenSerializado,
            expiracao);
    }

    public RefreshTokenGerado GerarRefreshToken()
    {
        var bytesAleatorios = RandomNumberGenerator.GetBytes(64);

        var token = Convert.ToBase64String(bytesAleatorios)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');

        var hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(token));

        return new RefreshTokenGerado(
            token,
            hash);
    }
    
    
    public byte[] CalcularHashRefreshToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != 86)
            throw new ArgumentException(
                "O refresh token possui formato inválido.",
                nameof(token));

        foreach (var caractere in token)
        {
            var valido =
                char.IsAsciiLetterOrDigit(caractere) ||
                caractere == '-' ||
                caractere == '_';

            if (!valido)
                throw new ArgumentException(
                    "O refresh token possui formato inválido.",
                    nameof(token));
        }

        return SHA256.HashData(
            Encoding.UTF8.GetBytes(token));
    }
    
}