using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.IA;

namespace apiParallelMe.Services;

internal sealed class ProvedorConversasConfiguravel(ModoConversa modo,
    ConfiguracaoSimulacaoIa simulacao, OpenAiConversas openAi) : IProvedorConversas
{
    public string Codigo => openAi.Codigo;

    public bool Disponivel => modo.EstadoLido is { } estado
        ? estado.Simulacao || PodeUsarOpenAi(estado)
        : simulacao.Habilitada || openAi.Disponivel;

    public async Task<TextoGerado> GerarAsync(string modelo, int maxTokens, IReadOnlyList<TurnoConversa> historico,
        string memorias, string mensagem, bool sugerirTitulo, EstiloConversa? estilo, CancellationToken ct)
    {
        var provedor = await SelecionarAsync(ct);
        return await provedor.GerarAsync(modelo, maxTokens, historico, memorias, mensagem, sugerirTitulo, estilo, ct);
    }

    public async Task<TextoGerado> GerarSugestaoVidaAsync(string modelo, int maxTokens, string cenario,
        CancellationToken ct)
    {
        var provedor = await SelecionarAsync(ct);
        return await provedor.GerarSugestaoVidaAsync(modelo, maxTokens, cenario, ct);
    }

    private async Task<IProvedorConversas> SelecionarAsync(CancellationToken ct)
    {
        var estado = await modo.ObterAsync(ct);
        if (estado.Codigo == ModoConversa.SimulacaoLocal)
            return new ProvedorConversasSimulado(simulacao.Atraso, simulacao.Falhar, demonstracaoPublica: false);
        if (estado.Codigo == ModoConversa.Demonstracao)
            return new ProvedorConversasSimulado(TimeSpan.Zero, simularFalha: false, demonstracaoPublica: true);
        if (PodeUsarOpenAi(estado))
            return openAi;

        throw new ParametroSistemaIndisponivelException("O modo de IA está indisponível.");
    }

    private bool PodeUsarOpenAi(EstadoModoConversa estado) =>
        (!estado.ControladoPeloPainel || estado.Codigo == ModoConversa.Real) && openAi.Disponivel;
}
