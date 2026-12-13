using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.DTOs.Comercial;
using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Data;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed record VinculoGooglePlay(string Aplicativo, string ObfuscatedAccountId);
public sealed record CompraGooglePlayVerificada(string Produto, string PlanoBase, string Plano, string Estado,
    DateTimeOffset ExpiraEm, bool Ativa, bool Teste);

public sealed class VerificacaoGooglePlay(HttpClient http, IConfiguration config, ParallelMeDbContext db, bool integracaoExternaPermitida = true)
{
    private const string Escopo = "https://www.googleapis.com/auth/androidpublisher";
    private const string OAuth = "https://oauth2.googleapis.com/token";
    private sealed record Credenciais(string Aplicativo, string Email, string ChavePrivada, byte[] ChaveVinculo);

    public VinculoGooglePlay Vinculo(Guid usuario)
    {
        var dados = Configuracao();
        return new(dados.Aplicativo, Identificador(usuario, dados.ChaveVinculo));
    }

    public async Task<(ResultadoFinanceiro Resultado, CompraGooglePlayVerificada? Compra)> VerificarAsync(
        Guid usuario, string compra, CancellationToken ct)
    {
        var dados = Configuracao();
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            var acesso = await TokenAsync(dados, limite.Token);
            var endereco = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/" +
                Uri.EscapeDataString(dados.Aplicativo) + "/purchases/subscriptionsv2/tokens/" + Uri.EscapeDataString(compra);
            using var req = new HttpRequestMessage(HttpMethod.Get, endereco);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acesso);
            using var resposta = await http.SendAsync(req, limite.Token);
            if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                return (ResultadoFinanceiro.NaoEncontrado, null);
            if (!resposta.IsSuccessStatusCode)
                throw Indisponivel();
            using var doc = await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(limite.Token),
                cancellationToken: limite.Token);
            var raiz = doc.RootElement;
            var titular = raiz.TryGetProperty("externalAccountIdentifiers", out var ident)
                ? Texto(ident, "obfuscatedExternalAccountId") : null;
            var esperado = Identificador(usuario, dados.ChaveVinculo);
            if (titular is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(titular), Encoding.UTF8.GetBytes(esperado)))
                return (ResultadoFinanceiro.NaoEncontrado, null);

            var estado = Texto(raiz, "subscriptionState");
            if (estado is null || !raiz.TryGetProperty("lineItems", out var itens) || itens.ValueKind != JsonValueKind.Array ||
                itens.GetArrayLength() != 1)
                return (ResultadoFinanceiro.Conflito, null);
            var item = itens[0];
            var produto = Texto(item, "productId");
            var planoBase = item.TryGetProperty("offerDetails", out var detalhes) ? Texto(detalhes, "basePlanId") : null;
            if (produto is null || planoBase is null || !DateTimeOffset.TryParse(Texto(item, "expiryTime"),
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var expiracao))
                return (ResultadoFinanceiro.Conflito, null);

            var plano = await db.Database.SqlQuery<string>($"""
                SELECT p.CodigoPlano AS [Value] FROM assinaturas.ProdutosLojas l
                JOIN assinaturas.Planos p ON p.PlanoId = l.PlanoId
                WHERE l.Loja = 'GOOGLE_PLAY' AND l.Aplicativo = {dados.Aplicativo} AND l.Produto = {produto}
                    AND l.PlanoBase = {planoBase}
                """).SingleOrDefaultAsync(ct);
            if (plano is null)
                return (ResultadoFinanceiro.NaoEncontrado, null);
            var ativa = expiracao > DateTimeOffset.UtcNow &&
                estado is ("SUBSCRIPTION_STATE_ACTIVE" or "SUBSCRIPTION_STATE_IN_GRACE_PERIOD" or "SUBSCRIPTION_STATE_CANCELED");
            return (ResultadoFinanceiro.Sucesso, new(produto, planoBase, plano, estado, expiracao, ativa, raiz.TryGetProperty("testPurchase", out _)));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is (HttpRequestException or OperationCanceledException
            or JsonException or CryptographicException or ArgumentException or InvalidOperationException))
        {
            throw Indisponivel();
        }
    }

    private async Task<string> TokenAsync(Credenciais dados, CancellationToken ct)
    {
        var agora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entrada = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" })) + "." +
            Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { iss = dados.Email, scope = Escopo, aud = OAuth, iat = agora, exp = agora + 300 }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(dados.ChavePrivada);
        var assinatura = rsa.SignData(Encoding.ASCII.GetBytes(entrada), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var corpo = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
            ["assertion"] = entrada + "." + Base64Url(assinatura)
        });
        using var resposta = await http.PostAsync(OAuth, corpo, ct);
        if (!resposta.IsSuccessStatusCode)
            throw Indisponivel();
        using var doc = await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return Texto(doc.RootElement, "access_token") is { Length: > 0 and <= 4096 } token ? token : throw Indisponivel();
    }

    private Credenciais Configuracao()
    {
        if (!integracaoExternaPermitida)
            throw Indisponivel();
        var aplicativo = config["GooglePlay:Aplicativo"];
        var email = config["GooglePlay:ContaServico"];
        var pem = config["GooglePlay:ChavePrivada"];
        var chave = config["GooglePlay:ChaveVinculo"];
        if (string.IsNullOrWhiteSpace(aplicativo) || string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(pem) || string.IsNullOrWhiteSpace(chave))
            throw Indisponivel();
        try
        {
            var bytes = Convert.FromBase64String(chave);
            return bytes.Length >= 32 ? new(aplicativo, email, pem, bytes) : throw Indisponivel();
        }
        catch (FormatException)
        {
            throw Indisponivel();
        }
    }

    private static string Identificador(Guid usuario, byte[] chave) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(chave, Encoding.ASCII.GetBytes($"parallelme/google-play/{usuario:D}")));

    private static string? Texto(JsonElement elemento, string propriedade) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propriedade, out var valor) &&
        valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static ParametroSistemaIndisponivelException Indisponivel() =>
        new("A verificação de assinaturas do Google Play está indisponível.");
}
