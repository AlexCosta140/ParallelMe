using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.Abstractions.Privacidade;

public sealed record ContaEncerradaParaRevisao(Guid UsuarioId, DateTime? DataAlteracao, Guid? PedidoId, string? StatusPedido);
public sealed record ProntidaoDesidentificacao(ContaEncerradaParaRevisao Conta, ResumoEncerramentoConta Pendencias,
    bool TemAtividadePendente)
{
    public bool PodePreparar => !TemAtividadePendente && Pendencias.PodeEncerrar && Conta.PedidoId is null;
}

public sealed record PedidoDesidentificacao(Guid PedidoId, Guid UsuarioId, Guid SolicitadoPor, Guid? AprovadoPor,
    string Status, DateTime CriadoEm, DateTime? FinalizadoEm);
public sealed record EventoDesidentificacao(long EventoId, Guid OperadorId, string Acao, string Motivo, DateTime DataEvento);
public sealed record MotivoDesidentificacao([Required, StringLength(500)] string Motivo);
public sealed record AprovarDesidentificacao([Required] bool? RetencaoRevisada, [Required, StringLength(500)] string Motivo);
public sealed record AplicarDesidentificacao([Required, StringLength(1024)] string SenhaAtual,
    [Required] bool? ConfirmoRemocao, [Required, StringLength(500)] string Motivo);

public enum DecisaoDesidentificacao { Aprovar, Rejeitar, Cancelar }
public enum StatusDesidentificacao { Sucesso, Proibido, NaoEncontrado, Invalido, Conflito }
public sealed record ResultadoDesidentificacao<T>(StatusDesidentificacao Status, T? Dados = default);

public interface IDesidentificacaoConta
{
    Task<ResultadoDesidentificacao<IReadOnlyList<ContaEncerradaParaRevisao>>> ContasAsync(Guid operador, int pagina, CancellationToken ct);
    Task<ResultadoDesidentificacao<ProntidaoDesidentificacao>> ProntidaoAsync(Guid operador, Guid usuario, CancellationToken ct);
    Task<ResultadoDesidentificacao<PedidoDesidentificacao>> CriarAsync(Guid operador, Guid usuario, string motivo, CancellationToken ct);
    Task<ResultadoDesidentificacao<IReadOnlyList<PedidoDesidentificacao>>> PedidosAsync(Guid operador, string? status, int pagina, CancellationToken ct);
    Task<ResultadoDesidentificacao<PedidoDesidentificacao>> ObterAsync(Guid operador, Guid id, CancellationToken ct);
    Task<ResultadoDesidentificacao<IReadOnlyList<EventoDesidentificacao>>> HistoricoAsync(Guid operador, Guid id, int pagina, CancellationToken ct);
    Task<ResultadoDesidentificacao<PedidoDesidentificacao>> DecidirAsync(Guid operador, Guid id, DecisaoDesidentificacao decisao,
        string motivo, CancellationToken ct);
    Task<ResultadoDesidentificacao<PedidoDesidentificacao>> AplicarAsync(Guid operador, Guid sessao, Guid id, string senha,
        string motivo, CancellationToken ct);
}
