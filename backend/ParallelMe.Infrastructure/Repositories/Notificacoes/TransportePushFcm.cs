using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ParallelMe.Infrastructure.Repositories.Notificacoes;

public enum ResultadoPush { Enviado, TentarNovamente, TokenInvalido, Falha }

public interface ITransportePush
{
    Task<ResultadoPush> EnviarAsync(string token, Guid notificacao, CancellationToken ct);
}

public sealed partial class TransportePushFcm(HttpClient http, IConfiguration configuracao) : ITransportePush
{
    private readonly SemaphoreSlim renovar = new(1);
    private (string Valor, DateTimeOffset Expira)? credencial;

    public async Task<ResultadoPush> EnviarAsync(string token, Guid notificacao, CancellationToken ct)
    {
        var projeto = configuracao["Push:Projeto"];
        if (projeto is null || !ProjetoValido().IsMatch(projeto))
            throw new InvalidOperationException("Projeto de push inválido.");

        using var pedido = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{projeto}/messages:send");
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        pedido.Content = JsonContent.Create(new
        {
            message = new
            {
                token,
                notification = new { title = "ParallelMe", body = "Você tem uma nova notificação." },
                data = new { notificacaoId = notificacao.ToString("D") }
            }
        });
        using var resposta = await http.SendAsync(pedido, ct);
        if (resposta.IsSuccessStatusCode)
            return ResultadoPush.Enviado;
        if (resposta.StatusCode == HttpStatusCode.NotFound && await TokenNaoRegistradoAsync(resposta, ct))
            return ResultadoPush.TokenInvalido;

        return resposta.StatusCode == HttpStatusCode.TooManyRequests || (int)resposta.StatusCode >= 500
            ? ResultadoPush.TentarNovamente : ResultadoPush.Falha;
    }

    private static async Task<bool> TokenNaoRegistradoAsync(HttpResponseMessage resposta, CancellationToken ct)
    {
        try
        {
            using var json = await resposta.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: ct);
            return json?.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("error", out var erro) && erro.ValueKind == JsonValueKind.Object &&
                erro.TryGetProperty("details", out var detalhes) && detalhes.ValueKind == JsonValueKind.Array &&
                detalhes.EnumerateArray().Any(d => d.ValueKind == JsonValueKind.Object &&
                    d.TryGetProperty("errorCode", out var codigo) && codigo.ValueKind == JsonValueKind.String &&
                    codigo.GetString() == "UNREGISTERED");
        }
        catch (JsonException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        await renovar.WaitAsync(ct);
        try
        {
            var agora = DateTimeOffset.UtcNow;
            if (credencial is { } existente && existente.Expira > agora.AddMinutes(1))
                return existente.Valor;

            var email = configuracao["Push:EmailContaServico"];
            var pem = configuracao["Push:ChavePrivadaPem"];
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(pem))
                throw new InvalidOperationException("Credencial de push indisponível.");
            const string destino = "https://oauth2.googleapis.com/token";
            var cabecalho = Base64UrlEncoder.Encode("""{"alg":"RS256","typ":"JWT"}""");
            var corpo = Base64UrlEncoder.Encode(JsonSerializer.Serialize(new
            {
                iss = email,
                aud = destino,
                scope = "https://www.googleapis.com/auth/firebase.messaging",
                iat = agora.ToUnixTimeSeconds(),
                exp = agora.AddMinutes(50).ToUnixTimeSeconds()
            }));
            var dados = $"{cabecalho}.{corpo}";
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            var assinatura = Base64UrlEncoder.Encode(rsa.SignData(Encoding.ASCII.GetBytes(dados),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            using var formulario = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = $"{dados}.{assinatura}"
            });
            using var resposta = await http.PostAsync(destino, formulario, ct);
            resposta.EnsureSuccessStatusCode();
            using var json = await resposta.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: ct)
                ?? throw new InvalidOperationException("Resposta OAuth indisponível.");
            var token = json.RootElement.GetProperty("access_token").GetString()
                ?? throw new InvalidOperationException("Acesso de push indisponível.");
            var validade = json.RootElement.GetProperty("expires_in").GetInt32();
            credencial = (token, agora.AddSeconds(Math.Clamp(validade, 1, 3600)));
            return token;
        }
        finally { renovar.Release(); }
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{4,29}$", RegexOptions.CultureInvariant)]
    private static partial Regex ProjetoValido();
}
