using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Infrastructure.Repositories.Armazenamento;

public interface IObjetosPrivados
{
    Task GravarAsync(Guid chave, byte[] bytes, CancellationToken ct);
    Task<byte[]> LerAsync(Guid chave, CancellationToken ct);
    Task ExcluirAsync(Guid chave, CancellationToken ct);
}

public sealed class AzureBlobPrivado(HttpClient http, TokenCredential credencial, IConfiguration configuracao)
    : IObjetosPrivados
{
    private static readonly TokenRequestContext Escopo = new(["https://storage.azure.com/.default"]);

    public async Task GravarAsync(Guid chave, byte[] bytes, CancellationToken ct)
    {
        using var pedido = await CriarAsync(HttpMethod.Put, chave, ct);
        pedido.Headers.Add("x-ms-blob-type", "BlockBlob");
        pedido.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        pedido.Content = new ByteArrayContent(bytes);
        using var resposta = await http.SendAsync(pedido, ct);
        if (resposta.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            var atual = await LerAsync(chave, ct);
            if (CryptographicOperations.FixedTimeEquals(SHA256.HashData(atual), SHA256.HashData(bytes)))
                return;
        }
        Validar(resposta);
    }

    public async Task<byte[]> LerAsync(Guid chave, CancellationToken ct)
    {
        using var pedido = await CriarAsync(HttpMethod.Get, chave, ct);
        using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, ct);
        Validar(resposta);
        var tamanho = resposta.Content.Headers.ContentLength;
        if (tamanho is null or <= 0 or > 10 * 1024 * 1024)
            throw Indisponivel();

        await using var fluxo = await resposta.Content.ReadAsStreamAsync(ct);
        var bytes = new byte[(int)tamanho.Value];
        await fluxo.ReadExactlyAsync(bytes, ct);
        return bytes;
    }

    public async Task ExcluirAsync(Guid chave, CancellationToken ct)
    {
        using var pedido = await CriarAsync(HttpMethod.Delete, chave, ct);
        pedido.Headers.Add("x-ms-delete-snapshots", "include");
        using var resposta = await http.SendAsync(pedido, ct);
        if (resposta.StatusCode != HttpStatusCode.NotFound)
            Validar(resposta);
    }

    private async Task<HttpRequestMessage> CriarAsync(HttpMethod metodo, Guid chave, CancellationToken ct)
    {
        var endereco = configuracao["Armazenamento:Nuvem:ContainerUrl"];
        if (!Uri.TryCreate(endereco?.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != "https" || baseUri.UserInfo.Length != 0 || baseUri.AbsolutePath.Length <= 1 ||
            !baseUri.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase) ||
            baseUri.Query.Length != 0 || baseUri.Fragment.Length != 0)
            throw Indisponivel();

        var token = await credencial.GetTokenAsync(Escopo, ct);
        var pedido = new HttpRequestMessage(metodo, new Uri(baseUri, chave.ToString("N")));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        pedido.Headers.Add("x-ms-version", "2023-11-03");
        pedido.Headers.Add("x-ms-date", DateTimeOffset.UtcNow.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        return pedido;
    }

    private static void Validar(HttpResponseMessage resposta)
    {
        if (!resposta.IsSuccessStatusCode)
            throw Indisponivel();
    }

    private static ParametroSistemaIndisponivelException Indisponivel()
        => new("Armazenamento privado temporariamente indisponível.");
}

internal static class ConteudoHibrido
{
    internal static async Task<byte[]> LerAsync(byte[]? local, Guid? chave, byte[]? hash,
        IObjetosPrivados? objetos, CancellationToken ct)
    {
        if (local is not null)
            return local;
        if (objetos is null || chave is not Guid id || hash is not { Length: 32 })
            throw new ParametroSistemaIndisponivelException("Conteúdo privado indisponível.");

        try
        {
            var bytes = await objetos.LerAsync(id, ct);
            if (CryptographicOperations.FixedTimeEquals(hash, SHA256.HashData(bytes)))
                return bytes;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or AuthenticationFailedException ||
            ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new ParametroSistemaIndisponivelException("Armazenamento privado temporariamente indisponível.");
        }
        throw new ParametroSistemaIndisponivelException("Falha de integridade no conteúdo privado.");
    }
}
