using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Application.Services.Usuarios;

public sealed class ValidacaoDadosPessoais(IParametroSistemaService parametros)
{
    public const string ChaveIdadeMinima = "USUARIOS.CADASTRO.IDADE_MINIMA";

    public async Task ValidarAsync(string? nome, string? sobrenome,
        DateOnly nascimento, DateOnly? nascimentoAnterior = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > 100)
            throw new DadosInvalidosException("Informe um nome de até 100 caracteres.");
        if (string.IsNullOrWhiteSpace(sobrenome) || sobrenome.Trim().Length > 150)
            throw new DadosInvalidosException("Informe um sobrenome de até 150 caracteres.");
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        if (nascimento == default || nascimento > hoje)
            throw new DadosInvalidosException("A data de nascimento é inválida.");
        // A manutenção da data já registrada não reaplica a idade mínima.
        if (nascimentoAnterior == nascimento) return;
        var minima = await ObterIdadeMinimaAsync(cancellationToken);
        if (nascimento > hoje.AddYears(-minima))
            throw new DadosInvalidosException($"A idade mínima exigida é de {minima} anos.");
    }

    public async Task<int> ObterIdadeMinimaAsync(CancellationToken cancellationToken = default)
    {
        var dados = await parametros.ObterObrigatoriosAsync([ChaveIdadeMinima], cancellationToken);
        var minima = dados.ObterInteiro(ChaveIdadeMinima);
        if (minima is < 18 or > 120)
            throw new ParametroSistemaIndisponivelException("Idade mínima configurada inválida.");
        return minima;
    }
}
