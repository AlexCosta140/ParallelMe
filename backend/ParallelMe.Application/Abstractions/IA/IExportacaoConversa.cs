using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public sealed record ConteudoExportacaoConversa(string? Titulo, IReadOnlyList<MensagemConversa> Mensagens);
public enum ResultadoExportacaoConversa { Sucesso, NaoEncontrada, LimiteExcedido }

public interface IExportacaoConversa
{
    Task<(ResultadoExportacaoConversa Resultado, ConteudoExportacaoConversa? Conteudo)> ExportarAsync(
        Guid usuario, Guid vida, Guid conversa, Guid? compartilhamento, long? de, long? ate, CancellationToken ct);
}
