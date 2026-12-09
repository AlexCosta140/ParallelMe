using ParallelMe.Application.DTOs.Suporte;

namespace ParallelMe.Application.Abstractions.Suporte;

public interface IAtendimentoSuporte
{
    Task<IReadOnlyList<ChamadoAtendimento>?> ListarAsync(Guid operador, string? status, int pagina, CancellationToken ct);
    Task<(ResultadoAtendimento Resultado, IReadOnlyList<MensagemAtendimento> Mensagens)> MensagensAsync(
        Guid operador, Guid chamado, int pagina, CancellationToken ct);
    Task<ResultadoAtendimento> AtenderAsync(Guid operador, Guid chamado, AtenderChamadoRequest dados, CancellationToken ct);
}
