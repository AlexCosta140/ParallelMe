using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.Abstractions.Privacidade;

public sealed record CriarExportacaoDados([Required, StringLength(1024)] string SenhaAtual);

public sealed record ExportacaoDadosPessoais(Guid ExportacaoId, DateTime CriadaEm, DateTime ExpiraEm,
    DateTime? RevogadaEm, string Status, bool NestaSessao);

public enum SecaoDadosPessoais { Perfil, AceitesConsentimentos, Historias, Memorias, Pagamentos, Solicitacoes, Conversas, Suporte, Arquivos, Chats, Comentarios, Notificacoes, PreferenciasNotificacoes, PreferenciasConta, Onboarding, Sessoes, IdentidadesExternas, Assinatura, Creditos, Armazenamento, Avatares, Missoes, EtapasMissoes, Bifurcacoes, Alternativas, Colecoes, ItensColecoes, HistoricoHistorias, HistoricoMemorias, HistoricoBifurcacoes, HistoricoAlternativas, Marcos, AgendaPessoal, AvisosVistosAgenda }

public sealed record PaginaDadosPessoais(Guid ExportacaoId, string Secao, int Pagina, object Dados);

public interface IExportacoesDadosPessoais
{
    Task<ExportacaoDadosPessoais?> AutorizarAsync(Guid usuario, Guid sessao, string senha, CancellationToken ct);
    Task<IReadOnlyList<ExportacaoDadosPessoais>> ListarAsync(Guid usuario, Guid sessao, int pagina, CancellationToken ct);
    Task<ExportacaoDadosPessoais?> ObterAsync(Guid usuario, Guid sessao, Guid id, CancellationToken ct);
    Task<bool> RevogarAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<PaginaDadosPessoais?> ExportarAsync(Guid usuario, Guid sessao, Guid id, SecaoDadosPessoais secao,
        int pagina, CancellationToken ct);
}
