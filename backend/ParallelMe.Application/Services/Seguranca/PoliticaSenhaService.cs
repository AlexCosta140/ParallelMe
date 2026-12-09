using System.Globalization;
using System.Text;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Seguranca;
public sealed class PoliticaSenhaService(IVerificadorSenhaComprometida verificador, ConfiguracoesSeguranca configuracoes) : IPoliticaSenhaService
{
    private static readonly HashSet<string> SenhasComuns = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password123!", "Password1234!", "Senha123456!", "Senha12345!",
        "Qwerty123!", "Qwerty12345!", "Admin123456!", "Abc123456!",
        "123456789Aa!", "Welcome123!", "P@ssw0rd123", "Brasil123!",
        "Senha123!", "Senha1234!", "Senha2025!", "Senha2026!",
        "Password2025!", "Password2026!", "Admin12345!", "Administrador123!",
        "Qwerty1234!", "Abc1234567!", "Welcome1234!", "Bemvindo123!",
        "Brasil2025!", "Brasil2026!", "Teste12345!", "Usuario123!",
        "MinhaSenha123!", "P@ssw0rd123!", "Letmein123!", "Password1!"
    };
    public async Task ValidarAsync(string? senha, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var config = await configuracoes.ObterSenhaAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(senha))
            throw new DadosInvalidosException("A senha é obrigatória.");
        // Limite preliminar em UTF-16; cada valor Unicode ocupa até duas unidades.
        if (senha.Length > config.Maximo * 2)
            throw new DadosInvalidosException($"A senha deve ter entre {config.Minimo} e {config.Maximo} caracteres.");
        try { _ = new UTF8Encoding(false, true).GetByteCount(senha); }
        catch (EncoderFallbackException) { throw new DadosInvalidosException("A senha contém caracteres inválidos."); }
        var lista = new List<Rune>();
        foreach (var rune in senha.EnumerateRunes()) lista.Add(rune);
        var caracteres = lista.ToArray();
        if (caracteres.Length < config.Minimo || caracteres.Length > config.Maximo)
            throw new DadosInvalidosException($"A senha deve ter entre {config.Minimo} e {config.Maximo} caracteres.");
        if (caracteres.Any(r => Rune.GetUnicodeCategory(r) == UnicodeCategory.Control))
            throw new DadosInvalidosException("A senha não pode conter caracteres de controle.");
        if (config.Maiuscula && !caracteres.Any(Rune.IsUpper)) throw new DadosInvalidosException("A senha deve conter maiúscula.");
        if (config.Minuscula && !caracteres.Any(Rune.IsLower)) throw new DadosInvalidosException("A senha deve conter minúscula.");
        if (config.Numero && !caracteres.Any(Rune.IsDigit)) throw new DadosInvalidosException("A senha deve conter número.");
        if (config.Especial && !caracteres.Any(r => Rune.IsPunctuation(r) || Rune.IsSymbol(r))) throw new DadosInvalidosException("A senha deve conter caractere especial.");
        if (config.Comuns && SenhasComuns.Contains(senha))
            throw new DadosInvalidosException("Escolha uma senha menos comum.");
        if (!config.Comprometidas) return;
        var resultado = await verificador.VerificarAsync(senha, config.TimeoutSegundos, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (resultado == ResultadoVerificacaoSenha.Comprometida)
            throw new DadosInvalidosException("Esta senha consta em vazamentos conhecidos. Escolha outra senha.");
        if (resultado != ResultadoVerificacaoSenha.NaoEncontrada &&
            (config.Rigoroso || resultado != ResultadoVerificacaoSenha.Indisponivel))
            throw new VerificacaoSenhaIndisponivelException();
    }
}
