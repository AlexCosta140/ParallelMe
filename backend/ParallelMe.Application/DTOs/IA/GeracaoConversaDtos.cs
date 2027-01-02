using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.IA;

public sealed class EnviarMensagemConversaRequest
{
    [Required, StringLength(4000)]
    public string Mensagem { get; init; } = "";

    public Guid OperacaoId { get; init; }
    public bool SomenteSimulacao { get; init; }
    [StringLength(30)]
    public string? ModoGeracao { get; init; }
    public byte[]? AnexoSimulacao { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? MimeAnexo { get; init; }
}

public sealed record RegenerarRespostaConversaRequest(Guid OperacaoId, bool SomenteSimulacao = false)
{
    [StringLength(30)]
    public string? ModoGeracao { get; init; }
}

public sealed record RespostaGeradaConversa(Guid OperacaoId, Guid MensagemId, string? Conteudo)
{
    public Guid? RespostaOriginalId { get; init; }
}

public enum ResultadoGeracaoConversa
{
    Sucesso, Processando, NaoEncontrada, Proibida, Conflito, SaldoInsuficiente, Indisponivel, Falhou, Interrompida, CotaAnexoInsuficiente
}
