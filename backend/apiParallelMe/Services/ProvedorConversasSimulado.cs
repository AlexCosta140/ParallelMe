using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.IA;

namespace apiParallelMe.Services;

internal sealed class ProvedorConversasSimulado(TimeSpan atraso, bool simularFalha,
    bool demonstracaoPublica) : IProvedorConversas
{
    // Usa os mesmos registros de modelos e créditos que o modo OpenAI.
    public string Codigo => "OPENAI";
    public bool Disponivel => true;

    public async Task<TextoGerado> GerarAsync(string modelo, int maxTokens, IReadOnlyList<TurnoConversa> historico,
        string memorias, string mensagem, bool sugerirTitulo, EstiloConversa? estilo, CancellationToken ct)
    {
        await Task.Delay(atraso, ct);
        ct.ThrowIfCancellationRequested();
        if (simularFalha)
            throw new ParametroSistemaIndisponivelException("Falha simulada do provedor de IA.");

        if (!demonstracaoPublica)
            return new("Resposta simulada localmente pelo ParallelMe.", 0, 0, null,
                sugerirTitulo ? "Conversa de teste local" : null);

        var exemplo = historico.Count == 0
            ? "Imagine que a sua versão paralela fez uma escolha diferente. Que decisão você gostaria de explorar nesta realidade?"
            : mensagem.Contains('?')
                ? "Pense em dois caminhos possíveis para essa decisão. O que mudaria na sua rotina em cada um deles?"
                : "Experimente registrar essa ideia como uma memória ou transformá-la em um primeiro passo nas Missões Reais.";

        return new($"Demonstração do Eu Paralelo\n\n{exemplo}", 0, 0, null,
            sugerirTitulo ? "Conversa demonstrativa" : null);
    }
    public async Task<TextoGerado> GerarSugestaoVidaAsync(string modelo, int maxTokens, string cenario, CancellationToken ct)
    {
        var resultado = await GerarAsync(modelo, maxTokens, [], "", cenario, false, null, ct);
        return resultado with
        {
            Conteudo = demonstracaoPublica
                ? """{"nome":"Realidade demonstrativa","descricao":"Nesta realidade de exemplo, você explora as consequências de uma decisão diferente. Use o editor para adaptar o ponto de partida à sua história."}"""
                : """{"nome":"Vida de teste local","descricao":"Uma proposta fictícia gerada na simulação local."}"""
        };
    }

}

internal sealed record ConfiguracaoSimulacaoIa(bool Habilitada, TimeSpan Atraso, bool Falhar,
    bool DemonstracaoPublica = false)
{
    internal const string ChaveDemonstracaoPublica = "IA:DemonstracaoProducao:Habilitada";

    internal static ConfiguracaoSimulacaoIa Ler(IConfiguration configuracao, IHostEnvironment ambiente)
    {
        if (ambiente.IsProduction() && configuracao.GetValue<bool>(ChaveDemonstracaoPublica))
            return new(true, TimeSpan.Zero, false, DemonstracaoPublica: true);

        var secao = configuracao.GetSection("IA:SimulacaoLocal");
        if (!secao.GetValue<bool>("Habilitada"))
            return new(false, TimeSpan.Zero, false);

        if (!ambiente.IsDevelopment())
            throw new InvalidOperationException("A simulação de IA está disponível somente no ambiente Development.");

        var atraso = secao.GetValue("AtrasoSegundos", 3);
        if (atraso is < 0 or > 15)
            throw new InvalidOperationException("O atraso da simulação de IA deve estar entre 0 e 15 segundos.");

        return new(true, TimeSpan.FromSeconds(atraso), secao.GetValue<bool>("Falhar"));
    }
}
