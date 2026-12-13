using ParallelMe.Application.Exceptions;
using ParallelMe.Infrastructure.Repositories.IA;

namespace apiParallelMe.Services;

internal sealed class ProvedorConversasSimulado(TimeSpan atraso, bool simularFalha) : IProvedorConversas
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

        return new("Resposta simulada localmente pelo ParallelMe.", 0, 0, null,
            sugerirTitulo ? "Conversa de teste local" : null);
    }
    public async Task<TextoGerado> GerarSugestaoVidaAsync(string modelo, int maxTokens, string cenario, CancellationToken ct)
    {
        var resultado = await GerarAsync(modelo, maxTokens, [], "", cenario, false, null, ct);
        return resultado with { Conteudo = """{"nome":"Vida de teste local","descricao":"Uma proposta fictícia gerada na simulação local."}""" };
    }

}

internal sealed record ConfiguracaoSimulacaoIa(bool Habilitada, TimeSpan Atraso, bool Falhar)
{
    internal static ConfiguracaoSimulacaoIa Ler(IConfiguration configuracao, IHostEnvironment ambiente)
    {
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
