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
}
