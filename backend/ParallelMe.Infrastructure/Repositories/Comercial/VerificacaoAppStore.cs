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

public sealed record VinculoAppStore(string Aplicativo, Guid AppAccountToken);
public sealed record CompraAppStoreVerificada(string Produto, string Plano, int Estado, DateTimeOffset ExpiraEm, bool Ativa, string Ambiente);

internal sealed record EvidenciaAppStore(string Aplicativo, string Ambiente, string Original, string Transacao,
    string Produto, string Plano, DateTimeOffset? Inicio, DateTimeOffset Fim, long? PrecoMil, string? Moeda,
    bool Ativa, bool Revogada);

public sealed class VerificacaoAppStore(HttpClient http, IConfiguration config, ParallelMeDbContext db, bool integracaoExternaPermitida = true)
{
    private sealed record Credenciais(string Aplicativo, string Emissor, string IdChave, string ChavePrivada,
        string Ambiente, string Host, byte[] ChaveVinculo);
    private sealed record Transacao(string Original, string Id, string Produto, int Estado, DateTimeOffset ExpiraEm,
        bool Revogada, DateTimeOffset? CompraEm, long? PrecoMil, string? Moeda);

    public VinculoAppStore Vinculo(Guid usuario)
    {
        var dados = Configuracao();
        return new(dados.Aplicativo, Identificador(usuario, dados.ChaveVinculo));
    }

    public async Task<(ResultadoFinanceiro Resultado, CompraAppStoreVerificada? Compra)> VerificarAsync(
        Guid usuario, string transacao, CancellationToken ct)
    {
        var (resultado, compra, _) = await ConsultarAsync(usuario, transacao, ct);
        return (resultado, compra);
    }

    internal async Task<(ResultadoFinanceiro Resultado, CompraAppStoreVerificada? Compra, EvidenciaAppStore? Evidencia)>
        ConsultarAsync(Guid usuario, string transacao, CancellationToken ct)
    {
        var dados = Configuracao();
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://{dados.Host}/inApps/v1/subscriptions/{Uri.EscapeDataString(transacao)}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(dados));
            using var resposta = await http.SendAsync(req, limite.Token);
            if (resposta.StatusCode == HttpStatusCode.NotFound)
                return (ResultadoFinanceiro.NaoEncontrado, null, null);
            if (!resposta.IsSuccessStatusCode)
                throw Indisponivel();

            using var doc = await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(limite.Token),
                cancellationToken: limite.Token);
            var raiz = doc.RootElement;
            if (Texto(raiz, "bundleId") != dados.Aplicativo || Texto(raiz, "environment") != dados.Ambiente)
                throw Indisponivel();

            var token = Identificador(usuario, dados.ChaveVinculo);
            var candidatas = raiz.GetProperty("data").EnumerateArray()
                .SelectMany(g => g.GetProperty("lastTransactions").EnumerateArray())
                .Select(item => Ler(item, dados, transacao, token)).OfType<Transacao>().ToList();
            if (candidatas.Count == 0)
                return (ResultadoFinanceiro.NaoEncontrado, null, null);
            if (candidatas.Count != 1)
                return (ResultadoFinanceiro.Conflito, null, null);

            var compra = candidatas[0];
            var plano = await db.Database.SqlQuery<string>($"""
                SELECT p.CodigoPlano AS [Value] FROM assinaturas.ProdutosLojas l
                JOIN assinaturas.Planos p ON p.PlanoId = l.PlanoId
                WHERE l.Loja = 'APP_STORE' AND l.Aplicativo = {dados.Aplicativo} AND l.Produto = {compra.Produto}
                    AND l.PlanoBase = ''
                """).SingleOrDefaultAsync(ct);
            if (plano is null)
                return (ResultadoFinanceiro.NaoEncontrado, null, null);
            var ativa = !compra.Revogada && compra.Estado == 1 && compra.ExpiraEm > DateTimeOffset.UtcNow;
            return (ResultadoFinanceiro.Sucesso, new(compra.Produto, plano, compra.Estado, compra.ExpiraEm, ativa, dados.Ambiente),
                new(dados.Aplicativo, dados.Ambiente, compra.Original, compra.Id, compra.Produto, plano, compra.CompraEm,
                    compra.ExpiraEm, compra.PrecoMil, compra.Moeda, ativa, compra.Revogada));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is (HttpRequestException or OperationCanceledException
            or JsonException or CryptographicException or ArgumentException or InvalidOperationException or FormatException
            or KeyNotFoundException))
        {
            throw Indisponivel();
        }
    }

    private static Transacao? Ler(JsonElement item, Credenciais dados, string solicitada, Guid token)
    {
        // A fonte é a resposta HTTPS da App Store Server API; a API local recebe somente o identificador da transação.
        var jws = Texto(item, "signedTransactionInfo");
        if (jws is null || jws.Length > 65536)
            return null;
        var partes = jws.Split('.');
        if (partes.Length != 3)
            return null;
        var corpo = partes[1].Replace('-', '+').Replace('_', '/');
        corpo = corpo.PadRight(corpo.Length + (4 - corpo.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Convert.FromBase64String(corpo));
        var t = doc.RootElement;

        var id = Texto(t, "transactionId");
        var original = Texto(t, "originalTransactionId");
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(original) ||
            Texto(t, "bundleId") != dados.Aplicativo || Texto(t, "environment") != dados.Ambiente ||
            (id != solicitada && original != solicitada) ||
            !Guid.TryParse(Texto(t, "appAccountToken"), out var titular) || titular != token ||
            Texto(t, "productId") is not { } produto || !t.TryGetProperty("expiresDate", out var expira) ||
            !expira.TryGetInt64(out var milissegundos) || !item.TryGetProperty("status", out var status) || !status.TryGetInt32(out var estado))
            return null;
        DateTimeOffset? inicio = t.TryGetProperty("purchaseDate", out var compra) && compra.TryGetInt64(out var ms)
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
        long? valor = t.TryGetProperty("price", out var preco) && preco.TryGetInt64(out var p) ? p : null;
        return new(original, id, produto, estado, DateTimeOffset.FromUnixTimeMilliseconds(milissegundos),
            estado == 5 || t.TryGetProperty("revocationDate", out _), inicio, valor, Texto(t, "currency"));
    }

    private static string Token(Credenciais dados)
    {
        var agora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entrada = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = dados.IdChave, typ = "JWT" })) +
            "." + Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss = dados.Emissor, iat = agora, exp = agora + 300, aud = "appstoreconnect-v1", bid = dados.Aplicativo
            }));
        using var chave = ECDsa.Create();
        chave.ImportFromPem(dados.ChavePrivada);
        return entrada + "." + Base64Url(chave.SignData(Encoding.ASCII.GetBytes(entrada), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    private Credenciais Configuracao()
    {
        if (!integracaoExternaPermitida)
            throw Indisponivel();
        var app = config["AppStore:Aplicativo"];
        var emissor = config["AppStore:Emissor"];
        var id = config["AppStore:IdChave"];
        var pem = config["AppStore:ChavePrivada"];
        var chave = config["AppStore:ChaveVinculo"];
        var ambiente = config["AppStore:Ambiente"];
        var host = ambiente switch
        {
            "Sandbox" => "api.storekit-sandbox.apple.com",
            "Production" => "api.storekit.apple.com",
            _ => null
        };
        if (string.IsNullOrWhiteSpace(app) || string.IsNullOrWhiteSpace(emissor) || string.IsNullOrWhiteSpace(id) ||
            string.IsNullOrWhiteSpace(pem) || string.IsNullOrWhiteSpace(chave) || host is null || ambiente is null)
            throw Indisponivel();
        try
        {
            var bytes = Convert.FromBase64String(chave);
            return bytes.Length >= 32 ? new(app, emissor, id, pem, ambiente, host, bytes) : throw Indisponivel();
        }
        catch (FormatException)
        {
            throw Indisponivel();
        }
    }

    private static Guid Identificador(Guid usuario, byte[] chave)
    {
        var dados = HMACSHA256.HashData(chave, Encoding.ASCII.GetBytes($"parallelme/app-store/{usuario:D}"));
        dados[6] = (byte)((dados[6] & 15) | 64);
        dados[8] = (byte)((dados[8] & 63) | 128);
        return new Guid(dados.AsSpan(0, 16), bigEndian: true);
    }

    private static string? Texto(JsonElement elemento, string propriedade) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propriedade, out var valor) &&
        valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static ParametroSistemaIndisponivelException Indisponivel() =>
        new("A verificação de assinaturas da App Store está indisponível.");
}
