using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Infrastructure.Repositories.Comercial;

public sealed class MercadoPago(HttpClient http, IConfiguration config) : GatewayPagamento
{
    private const string Secao = "MercadoPago:";
    private string Configuracao(string chave) => config[Secao + chave] is { Length: > 0 } valor
        ? valor : throw new ParametroSistemaIndisponivelException("Mercado Pago não configurado.");

    public override string Codigo => "MERCADO_PAGO";

    public override string Ambiente => Configuracao("Ambiente") switch
    {
        "TESTE" => "TESTE",
        "PRODUCAO" => "PRODUCAO",
        _ => throw new ParametroSistemaIndisponivelException("Ambiente de pagamento inválido.")
    };

    internal override async Task<string?> CriarPreferenciaAsync(Guid id, string nome, decimal valor, string moeda,
        DateTime expira, CancellationToken ct)
    {
        var retorno = UrlConfigurada("UrlRetorno");
        var webhook = UrlConfigurada("UrlWebhook");
        using var resposta = await EnviarAsync(HttpMethod.Post, "checkout/preferences", new
        {
            items = new[] { new { id = id.ToString("N"), title = nome, quantity = 1, currency_id = moeda, unit_price = valor } },
            external_reference = id.ToString("D"),
            notification_url = webhook,
            back_urls = new { success = retorno, pending = retorno, failure = retorno },
            expires = true,
            expiration_date_from = DateTime.SpecifyKind(expira.AddMinutes(-30), DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture),
            expiration_date_to = DateTime.SpecifyKind(expira, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture),
            payment_methods = new { excluded_payment_types = new[] { new { id = "ticket" }, new { id = "atm" } } }
        }, id, ct);
        var campo = Ambiente == "TESTE" ? "sandbox_init_point" : "init_point";
        var url = resposta.RootElement.GetProperty(campo).GetString();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ParametroSistemaIndisponivelException("URL de pagamento inválida.");
        return uri.AbsoluteUri;
    }

    internal override async Task<PagamentoMercadoPago> ConsultarAsync(long id, CancellationToken ct)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, $"v1/payments/{id}", null, null, ct);
        var p = resposta.RootElement;
        if (p.GetProperty("id").GetInt64() != id ||
            p.GetProperty("collector_id").GetInt64().ToString(CultureInfo.InvariantCulture) != Configuracao("VendedorId") ||
            p.GetProperty("live_mode").GetBoolean() != (Ambiente == "PRODUCAO"))
            throw new ParametroSistemaIndisponivelException("Pagamento recebido de um ambiente ou vendedor inesperado.");

        Guid.TryParse(p.GetProperty("external_reference").GetString(), out var transacao);
        return new(id, transacao, p.GetProperty("status").GetString() ?? "",
            p.GetProperty("transaction_amount").GetDecimal(), p.GetProperty("currency_id").GetString() ?? "");
    }

    internal override async Task<EstornoMercadoPago> EstornarAsync(long id, Guid operacao, decimal valor, CancellationToken ct)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, $"v1/payments/{id}/refunds", new { amount = valor }, operacao, ct);
        return LerEstorno(resposta.RootElement, id);
    }

    internal override async Task<EstornoMercadoPago> ConsultarEstornoAsync(long id, long estorno, CancellationToken ct)
    {
        using var resposta = await EnviarAsync(HttpMethod.Get, $"v1/payments/{id}/refunds/{estorno}", null, null, ct);
        return LerEstorno(resposta.RootElement, id);
    }

    private static EstornoMercadoPago LerEstorno(JsonElement json, long pagamento)
    {
        if (json.GetProperty("payment_id").GetInt64() != pagamento)
            throw new ParametroSistemaIndisponivelException("O estorno não corresponde à cobrança.");
        return new(json.GetProperty("id").GetInt64(), json.GetProperty("status").GetString() ?? "",
            json.GetProperty("amount").GetDecimal());
    }

    internal override bool ValidarNotificacao(long pagamento, string requestId, string assinatura)
    {
        var partes = assinatura.Split(',', StringSplitOptions.TrimEntries);
        var tempos = partes.Where(p => p.StartsWith("ts=", StringComparison.Ordinal)).ToArray();
        var hashes = partes.Where(p => p.StartsWith("v1=", StringComparison.Ordinal)).ToArray();
        if (requestId.Length is < 1 or > 160 || tempos.Length != 1 || hashes.Length != 1 ||
            !long.TryParse(tempos[0].AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var ts) ||
            assinatura.Length > 512 || hashes[0].Length != 67 || !hashes[0].AsSpan(3).ToArray().All(Uri.IsHexDigit))
            return false;

        var agora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (ts < agora - 300 || ts > agora + 300)
            return false;

        var manifesto = FormattableString.Invariant($"id:{pagamento};request-id:{requestId};ts:{ts};");
        var esperado = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Configuracao("ChaveWebhook")), Encoding.UTF8.GetBytes(manifesto));
        return CryptographicOperations.FixedTimeEquals(esperado, Convert.FromHexString(hashes[0][3..]));
    }

    private string UrlConfigurada(string chave)
    {
        if (!Uri.TryCreate(Configuracao(chave), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo))
            throw new ParametroSistemaIndisponivelException("URL do Mercado Pago inválida.");
        return uri.AbsoluteUri;
    }

    private async Task<JsonDocument> EnviarAsync(HttpMethod metodo, string rota, object? corpo,
        Guid? idempotencia, CancellationToken ct)
    {
        using var pedido = new HttpRequestMessage(metodo, new Uri(new Uri("https://api.mercadopago.com/"), rota));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Configuracao("AccessToken"));
        if (idempotencia is Guid id)
            pedido.Headers.Add("X-Idempotency-Key", id.ToString("D"));
        if (corpo is not null)
            pedido.Content = JsonContent.Create(corpo);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var resposta = await http.SendAsync(pedido, limite.Token);
            if (!resposta.IsSuccessStatusCode)
                throw new ParametroSistemaIndisponivelException("Operação aguardando confirmação do Mercado Pago.");
            return await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(limite.Token), cancellationToken: limite.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            throw new ParametroSistemaIndisponivelException("Mercado Pago temporariamente indisponível.");
        }
    }
}

internal sealed record PagamentoMercadoPago(long Id, Guid TransacaoId, string Status, decimal Valor, string Moeda);
internal sealed record EstornoMercadoPago(long Id, string Status, decimal Valor);
