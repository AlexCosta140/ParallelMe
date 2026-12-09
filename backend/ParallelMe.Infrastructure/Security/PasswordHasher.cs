using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ParallelMe.Application.Abstractions.Seguranca;

namespace ParallelMe.Infrastructure.Security;

public class PasswordHasher : IPasswordHasher
{
    private const string Algoritmo = "PBKDF2-HMAC-SHA256";

    private const int Iteracoes = 600_000;
    private const int TamanhoSalt = 16;
    private const int TamanhoHash = 32;

    public PasswordHashResult GerarHash(string senha)
    {
        if (string.IsNullOrEmpty(senha))
            throw new ArgumentException("A senha é obrigatória.");

        byte[] salt = RandomNumberGenerator.GetBytes(TamanhoSalt);

        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(senha),
            salt,
            Iteracoes,
            HashAlgorithmName.SHA256,
            TamanhoHash);

        string parametros = JsonSerializer.Serialize(new
        {
            salt = Convert.ToBase64String(salt),
            iterations = Iteracoes,
            hashLength = TamanhoHash,
            prf = "HMAC-SHA256"
        });

        return new PasswordHashResult(
            Convert.ToBase64String(hash),
            Algoritmo,
            parametros);
    }

    public bool VerificarSenha(
        string senha,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash) =>
        VerificarSenhaDetalhada(senha, passwordHash, algoritmoHash, parametrosHash)
            == ResultadoVerificacaoHash.SenhaCorrespondente;

    public ResultadoVerificacaoHash VerificarSenhaDetalhada(
        string senha,
        string passwordHash,
        string algoritmoHash,
        string? parametrosHash)
    {
        if (string.IsNullOrEmpty(senha) ||
            string.IsNullOrWhiteSpace(passwordHash) ||
            string.IsNullOrWhiteSpace(algoritmoHash))
        {
            return ResultadoVerificacaoHash.DadosHashInvalidos;
        }

        if (!string.Equals(
                algoritmoHash,
                Algoritmo,
                StringComparison.Ordinal))
        {
            return ResultadoVerificacaoHash.AlgoritmoNaoSuportado;
        }

        if (string.IsNullOrWhiteSpace(parametrosHash))
            return ResultadoVerificacaoHash.DadosHashInvalidos;

        try
        {
            using JsonDocument documento = JsonDocument.Parse(parametrosHash);

            JsonElement raiz = documento.RootElement;

            if (raiz.ValueKind != JsonValueKind.Object)
                return ResultadoVerificacaoHash.DadosHashInvalidos;

            var nomes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var propriedade in raiz.EnumerateObject())
                if (!nomes.Add(propriedade.Name))
                    return ResultadoVerificacaoHash.DadosHashInvalidos;

            if (!raiz.TryGetProperty("salt", out var saltElemento) ||
                !raiz.TryGetProperty("iterations", out var iteracoesElemento) ||
                !raiz.TryGetProperty("hashLength", out var tamanhoElemento) ||
                !raiz.TryGetProperty("prf", out var prfElemento))
            {
                return ResultadoVerificacaoHash.DadosHashInvalidos;
            }

            if (saltElemento.ValueKind != JsonValueKind.String ||
                prfElemento.ValueKind != JsonValueKind.String ||
                iteracoesElemento.ValueKind != JsonValueKind.Number ||
                tamanhoElemento.ValueKind != JsonValueKind.Number ||
                !iteracoesElemento.TryGetInt32(out int iteracoes) ||
                !tamanhoElemento.TryGetInt32(out int tamanhoHash))
            {
                return ResultadoVerificacaoHash.DadosHashInvalidos;
            }

            if (iteracoes < 100_000 || iteracoes > 2_000_000)
                return ResultadoVerificacaoHash.DadosHashInvalidos;

            if (tamanhoHash != TamanhoHash)
                return ResultadoVerificacaoHash.DadosHashInvalidos;

            if (prfElemento.GetString() != "HMAC-SHA256")
                return ResultadoVerificacaoHash.DadosHashInvalidos;

            byte[] salt = Convert.FromBase64String(
                saltElemento.GetString()!);

            byte[] hashArmazenado = Convert.FromBase64String(
                passwordHash);

            if (salt.Length < 16 || salt.Length > 64)
                return ResultadoVerificacaoHash.DadosHashInvalidos;

            if (hashArmazenado.Length != tamanhoHash)
                return ResultadoVerificacaoHash.DadosHashInvalidos;

            byte[] hashCalculado = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(senha),
                salt,
                iteracoes,
                HashAlgorithmName.SHA256,
                tamanhoHash);

            return CryptographicOperations.FixedTimeEquals(
                hashCalculado,
                hashArmazenado)
                ? ResultadoVerificacaoHash.SenhaCorrespondente
                : ResultadoVerificacaoHash.SenhaDiferente;
        }
        catch (JsonException)
        {
            return ResultadoVerificacaoHash.DadosHashInvalidos;
        }
        catch (FormatException)
        {
            return ResultadoVerificacaoHash.DadosHashInvalidos;
        }
        catch (ArgumentException)
        {
            return ResultadoVerificacaoHash.DadosHashInvalidos;
        }
    }
}
