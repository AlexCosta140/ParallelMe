namespace apiParallelMe.Services;

internal static class ModoConversa
{
    internal const string Indisponivel = "INDISPONIVEL";

    internal static string Obter(ConfiguracaoSimulacaoIa simulacao, IConfiguration configuracao)
    {
        if (simulacao.Habilitada)
            return simulacao.DemonstracaoPublica ? "DEMONSTRACAO" : "SIMULACAO_LOCAL";

        return configuracao.GetValue<bool>("IA:ConversaReal:Habilitada") &&
            !string.IsNullOrWhiteSpace(configuracao["OpenAI:ApiKey"])
            ? "REAL"
            : Indisponivel;
    }
}
