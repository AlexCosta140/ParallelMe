using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IGeracaoConversas
{
    Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> EnviarAsync(
        Guid usuario, Guid vida, Guid conversa, EnviarMensagemConversaRequest dados, CancellationToken ct);
    Task<(ResultadoGeracaoConversa Resultado, RespostaGeradaConversa? Resposta)> RegenerarAsync(
        Guid usuario, Guid vida, Guid conversa, Guid respostaOriginal, Guid operacao, CancellationToken ct);
    Task<ResultadoGeracaoConversa> InterromperAsync(Guid usuario, Guid vida, Guid conversa, Guid operacao,
        CancellationToken ct);
}
