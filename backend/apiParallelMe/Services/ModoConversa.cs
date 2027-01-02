using ParallelMe.Application.Abstractions.Admin;

namespace apiParallelMe.Services;

internal sealed record EstadoModoConversa(string Codigo, bool ControladoPeloPainel)
{
    internal bool Simulacao => Codigo is ModoConversa.SimulacaoLocal or ModoConversa.Demonstracao;
}

internal sealed class ModoConversa(IParametroSistemaRepository parametros, IHostEnvironment ambiente,
    ConfiguracaoSimulacaoIa simulacao, IConfiguration configuracao)
{
    internal const string Chave = "IA.CONVERSAS.MODO";
    internal const string Servidor = "SERVIDOR";
    internal const string Desativada = "DESATIVADA";
    internal const string Demonstracao = "DEMONSTRACAO";
    internal const string Real = "REAL";
    internal const string SimulacaoLocal = "SIMULACAO_LOCAL";
    internal const string Indisponivel = "INDISPONIVEL";

    private Task<EstadoModoConversa>? leitura;

    internal bool EmProducao => ambiente.IsProduction();
    internal bool ChaveOpenAiConfigurada => !string.IsNullOrWhiteSpace(configuracao["OpenAI:ApiKey"]);
    internal EstadoModoConversa? EstadoLido =>
        leitura is { IsCompletedSuccessfully: true } concluida ? concluida.Result : null;

    internal Task<EstadoModoConversa> ObterAsync(CancellationToken ct) =>
        leitura ??= CarregarAsync(ct);

    private async Task<EstadoModoConversa> CarregarAsync(CancellationToken ct)
    {
        if (!EmProducao)
            return Resolver(null);

        var parametro = (await parametros.ObterAsync([Chave], ct)).SingleOrDefault();
        var valor = parametro is null ? null
            : parametro.Ativo && parametro.TipoValor == "TEXTO"
                ? parametro.Valor ?? Desativada
                : Desativada;
        return Resolver(valor);
    }

    internal EstadoModoConversa Resolver(string? valor)
    {
        if (EmProducao && valor is not (null or Servidor))
        {
            return new(valor switch
            {
                Demonstracao => Demonstracao,
                Real when ChaveOpenAiConfigurada => Real,
                _ => Indisponivel
            }, true);
        }

        if (simulacao.Habilitada)
            return new(simulacao.DemonstracaoPublica ? Demonstracao : SimulacaoLocal, false);

        return new(configuracao.GetValue<bool>("IA:ConversaReal:Habilitada") && ChaveOpenAiConfigurada
            ? Real
            : Indisponivel, false);
    }
}
