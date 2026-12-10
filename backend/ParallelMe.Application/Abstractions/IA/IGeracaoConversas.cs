using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IGeracaoConversas
{
    Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> EnviarAsync(
        Guid usuario, Guid vida, Guid conversa, EnviarMensagemConversaRequest dados, CancellationToken ct);
}
