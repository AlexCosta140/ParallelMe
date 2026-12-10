using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.IA;

public sealed class EnviarMensagemConversaRequest
{
    [Required, StringLength(4000)]
    public string Mensagem { get; init; } = "";

    public Guid OperacaoId { get; init; }
}

public sealed record RespostaGeradaConversa(Guid OperacaoId, Guid MensagemId, string? Conteudo);

public enum ResultadoGeracaoConversa
{
    Sucesso, Processando, NaoEncontrada, Proibida, Conflito, SaldoInsuficiente, Indisponivel, Falhou, Interrompida
}
