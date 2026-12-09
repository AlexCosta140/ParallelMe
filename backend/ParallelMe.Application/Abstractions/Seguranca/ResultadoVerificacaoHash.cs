namespace ParallelMe.Application.Abstractions.Seguranca;

public enum ResultadoVerificacaoHash
{
    SenhaCorrespondente = 1,
    SenhaDiferente = 2,
    AlgoritmoNaoSuportado = 3,
    DadosHashInvalidos = 4
}
