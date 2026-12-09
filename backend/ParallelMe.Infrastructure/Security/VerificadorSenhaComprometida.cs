using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using ParallelMe.Application.Abstractions.Seguranca;
namespace ParallelMe.Infrastructure.Security;
public sealed class VerificadorSenhaComprometida(HttpClient http, ILogger<VerificadorSenhaComprometida> logger) : IVerificadorSenhaComprometida
{
    public async Task<ResultadoVerificacaoSenha> VerificarAsync(string senha, int timeoutSegundos, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (timeoutSegundos is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(timeoutSegundos));
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(senha)));
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        prazo.CancelAfter(TimeSpan.FromSeconds(timeoutSegundos));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.pwnedpasswords.com/range/" + hash[..5]);
            request.Headers.Add("Add-Padding", "true");
            request.Headers.UserAgent.ParseAdd("ParallelMe/1.0");
            using var response = await http.SendAsync(request, prazo.Token);
            if (response.StatusCode != System.Net.HttpStatusCode.OK) return Indisponivel();
            var conteudo = await response.Content.ReadAsStringAsync(prazo.Token);
            bool encontrou = false;
            int linhas = 0;
            foreach (var linha in conteudo.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var partes = linha.Split(':');
                if (partes.Length != 2 || partes[0].Length != 35 || !partes[0].All(Uri.IsHexDigit) ||
                    !long.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var quantidade))
                    return Indisponivel();
                linhas++;
                if (quantidade > 0 && string.Equals(partes[0], hash[5..], StringComparison.OrdinalIgnoreCase))
                    encontrou = true;
            }
            prazo.Token.ThrowIfCancellationRequested();
            if (linhas == 0) return Indisponivel();
            return encontrou ? ResultadoVerificacaoSenha.Comprometida : ResultadoVerificacaoSenha.NaoEncontrada;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return Indisponivel(); }
        catch (HttpRequestException) { return Indisponivel(); }
        catch (IOException) { return Indisponivel(); }
    }
    private ResultadoVerificacaoSenha Indisponivel()
    {
        logger.LogWarning("Serviço de verificação de senhas comprometidas indisponível ou resposta inválida.");
        return ResultadoVerificacaoSenha.Indisponivel;
    }
}
