using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.Abstractions.Privacidade;

public sealed record SolicitacaoEmAtendimento(Guid SolicitacaoPrivacidadeId, Guid UsuarioId, string Protocolo,
    string TipoSolicitacao, string StatusSolicitacao, string? DescricaoSolicitacao, string? EscopoSolicitacao,
    bool IdentidadeVerificada, DateTime DataRecebimento, DateTime? DataLimiteResposta, DateTime? DataConclusao,
    string? RespostaTitular, string? MotivoIndeferimento, Guid? ResponsavelUsuarioId, byte[] VersaoAtendimento);

public sealed record EventoSolicitacao(long HistoricoSolicitacaoId, string? StatusAnterior, string StatusNovo,
    string Acao, string? Descricao, Guid? RealizadoPorUsuarioId, DateTime DataEvento);

public sealed record AssumirSolicitacao([Required, Length(8, 8)] byte[] VersaoAtendimento);
public sealed record PedirComplemento([Required, StringLength(1500)] string Pergunta,
    [Required, Length(8, 8)] byte[] VersaoAtendimento);
public sealed record ResponderComplemento([Range(1, long.MaxValue)] long EventoId,
    [Required, StringLength(1500)] string Resposta);
public sealed record DecidirSolicitacao(
    [Required, RegularExpression("DEFERIDA|PARCIALMENTE_DEFERIDA|INDEFERIDA")] string Decisao,
    [Required, StringLength(1000)] string Fundamentacao,
    [Required, Length(8, 8)] byte[] VersaoAtendimento,
    bool IdentidadeVerificada = false);

public enum StatusAtendimentoPrivacidade { Sucesso, Proibido, NaoEncontrado, Invalido, Conflito }
public sealed record ResultadoAtendimentoPrivacidade<T>(StatusAtendimentoPrivacidade Status, T? Dados = default);

public interface IAtendimentoPrivacidade
{
    Task<ResultadoAtendimentoPrivacidade<IReadOnlyList<SolicitacaoEmAtendimento>>> ListarAsync(
        Guid operador, string? status, int pagina, CancellationToken ct);
    Task<ResultadoAtendimentoPrivacidade<SolicitacaoEmAtendimento>> ObterAsync(Guid operador, Guid id, CancellationToken ct);
    Task<ResultadoAtendimentoPrivacidade<IReadOnlyList<EventoSolicitacao>>> HistoricoAsync(
        Guid operador, Guid id, int pagina, CancellationToken ct);
    Task<StatusAtendimentoPrivacidade> AssumirAsync(Guid operador, Guid id, AssumirSolicitacao dados, CancellationToken ct);
    Task<StatusAtendimentoPrivacidade> SolicitarComplementoAsync(Guid operador, Guid id, PedirComplemento dados, CancellationToken ct);
    Task<StatusAtendimentoPrivacidade> DecidirAsync(Guid operador, Guid id, DecidirSolicitacao dados, CancellationToken ct);
    Task<StatusAtendimentoPrivacidade> ComplementarAsync(Guid usuario, Guid id, ResponderComplemento dados, CancellationToken ct);
}
