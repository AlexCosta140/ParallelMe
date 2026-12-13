using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Infrastructure.Repositories.IA;

public interface IProvedorAvatares
{
    bool Disponivel { get; }
    Task<byte[]> GerarAsync(string modelo, string estilo, FotoPerfil referencia, CancellationToken ct);
}

public sealed class ProvedorAvatares(HttpClient http, IConfiguration config) : IProvedorAvatares
{
    public bool Disponivel => bool.TryParse(config["OpenAI:AvataresHabilitados"], out var habilitado) && habilitado &&
        !string.IsNullOrWhiteSpace(config["OpenAI:ApiKey"]);

    public async Task<byte[]> GerarAsync(string modelo, string estilo, FotoPerfil referencia, CancellationToken ct)
    {
        var visual = estilo switch
        {
            "AQUARELA" => "retrato artístico em aquarela",
            "QUADRINHOS" => "ilustração em estilo de história em quadrinhos",
            _ => "retrato em ilustração digital"
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/images/edits");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config["OpenAI:ApiKey"]);
        using var dados = new MultipartFormDataContent();
        dados.Add(new StringContent(modelo), "model");
        dados.Add(new StringContent("1024x1024"), "size");
        dados.Add(new StringContent("low"), "quality");
        dados.Add(new StringContent("png"), "output_format");
        dados.Add(new StringContent($"Crie um único avatar ficcional: {visual}. " +
            "Use a foto enviada como referência da pessoa autorizada. Fundo simples, sem texto nem logotipos."), "prompt");
        var foto = new ByteArrayContent(referencia.Conteudo);
        foto.Headers.ContentType = new MediaTypeHeaderValue(referencia.TipoMime);
        dados.Add(foto, "image", referencia.TipoMime == "image/png" ? "referencia.png" : "referencia.jpg");
        req.Content = dados;

        try
        {
            using var resposta = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resposta.IsSuccessStatusCode)
                throw Falha();
            await resposta.Content.LoadIntoBufferAsync(3 * 1024 * 1024, ct);
            using var json = await JsonDocument.ParseAsync(await resposta.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var base64 = json.RootElement.GetProperty("data")[0].GetProperty("b64_json").GetString();
            if (base64 is null || base64.Length > ((IFotoPerfil.LimiteBytes + 2) / 3) * 4)
                throw Falha();
            return Convert.FromBase64String(base64);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or FormatException or
            InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw Falha();
        }
    }

    private static ParametroSistemaIndisponivelException Falha() =>
        new("O provedor de avatares não concluiu a operação.");
}
