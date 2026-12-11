using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.Seguranca;

namespace apiParallelMe.Services;

public sealed class ValidadorIdentidadeExterna(IHttpClientFactory http, IConfiguration config, IMemoryCache cache)
    : IValidadorIdentidadeExterna
{
    public bool Disponivel(ProvedorExterno provedor) => !string.IsNullOrWhiteSpace(Audiencia(provedor));

    public async Task<ProvaExterna?> ValidarAsync(ProvedorExterno provedor, string idToken, CancellationToken ct)
    {
        var audiencia = Audiencia(provedor);
        if (string.IsNullOrWhiteSpace(audiencia))
            return null;

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false, MaximumTokenSizeInBytes = 16384 };
        if (idToken.Count(c => c == '.') != 2 || !handler.CanReadToken(idToken))
            return null;

        try
        {
            var jwt = handler.ReadJwtToken(idToken);
            if (jwt.Header.Alg != SecurityAlgorithms.RsaSha256 || jwt.Header.Kid is not { Length: > 0 and <= 128 } kid)
                return null;
            var chaves = await ObterChavesAsync(provedor, ct);
            var chave = chaves.FirstOrDefault(c => c.KeyId == kid && c.KeySize >= 2048);
            if (chave is null)
                return null;

            var principal = handler.ValidateToken(idToken, new TokenValidationParameters
            {
                ValidIssuers = provedor == ProvedorExterno.Google
                    ? ["https://accounts.google.com", "accounts.google.com"] : ["https://appleid.apple.com"],
                ValidAudience = audiencia,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                ValidateIssuer = true,
                ValidateAudience = true,
                RequireSignedTokens = true,
                RequireExpirationTime = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = chave,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            }, out _);

            var subject = principal.FindFirst("sub")?.Value;
            var nonce = principal.FindFirst("nonce")?.Value;
            var autorizado = principal.FindFirst("azp")?.Value;
            if (subject is not { Length: > 0 and <= 255 } ||
                subject.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')) ||
                nonce is not { Length: 64 } || !nonce.All(char.IsAsciiHexDigit) ||
                (autorizado is null && jwt.Audiences.Skip(1).Any()) ||
                (autorizado is not null && !string.Equals(autorizado, audiencia, StringComparison.Ordinal)))
                return null;
            return new(subject, nonce);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }

    private string? Audiencia(ProvedorExterno provedor)
        => config[provedor == ProvedorExterno.Google ? "IdentidadesExternas:Google:ClientId" : "IdentidadesExternas:Apple:ClientId"]?.Trim();

    private async Task<IReadOnlyList<SecurityKey>> ObterChavesAsync(ProvedorExterno provedor, CancellationToken ct)
    {
        var chaves = await cache.GetOrCreateAsync((typeof(ValidadorIdentidadeExterna), provedor), async item =>
        {
            item.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var endereco = provedor == ProvedorExterno.Google
                ? "https://www.googleapis.com/oauth2/v3/certs" : "https://appleid.apple.com/auth/keys";
            try
            {
                using var cliente = http.CreateClient(nameof(ValidadorIdentidadeExterna));
                using var resposta = await cliente.GetAsync(endereco, HttpCompletionOption.ResponseHeadersRead, ct);
                resposta.EnsureSuccessStatusCode();
                await resposta.Content.LoadIntoBufferAsync(65536, ct);
                var jwks = new JsonWebKeySet(await resposta.Content.ReadAsStringAsync(ct));
                return jwks.GetSigningKeys().ToArray();
            }
            catch (Exception ex) when (ex is HttpRequestException or ArgumentException or System.Text.Json.JsonException ||
                ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                throw new ParametroSistemaIndisponivelException("As chaves do provedor de identidade estão indisponíveis.");
            }
        });
        return chaves ?? [];
    }
}
