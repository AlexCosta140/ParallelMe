using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.Abstractions.Privacidade;

public sealed record PedidoEncerramentoConta(Guid EncerramentoId, string Status, DateTime CriadoEm, DateTime? FinalizadoEm);
public sealed record ResumoEncerramentoConta(int VidasPendentes, PendenciasFinanceirasConta Financeiro,
    bool AdministradorAtivo)
{
    public bool PodeEncerrar => VidasPendentes == 0 && !Financeiro.TemPendencias && !AdministradorAtivo;
}

public sealed record VidaDoTitular(Guid VidaId, string Nome, byte StatusVida, DateTime? ExclusaoDefinitivaPrevistaEm);
public sealed record PendenciasFinanceirasConta(int Assinaturas, int VidasAdicionais, int PacotesEspaco,
    int Pagamentos, int Estornos)
{
    public bool TemPendencias => Assinaturas > 0 || VidasAdicionais > 0 || PacotesEspaco > 0 || Pagamentos > 0 || Estornos > 0;
}

public sealed record EventoEncerramentoConta(long EventoId, string Acao, DateTime DataEvento);
public sealed record PedidoEncerramentoAdministrativo(Guid EncerramentoId, Guid UsuarioId, string Status,
    DateTime CriadoEm, DateTime? FinalizadoEm);

public sealed record ConfirmarEncerramentoConta([Required, StringLength(1024)] string SenhaAtual,
    [Required] bool? ConfirmoEncerramento);

public enum StatusEncerramentoConta { Sucesso, NaoEncontrado, Proibido, Conflito }
public sealed record ResultadoEncerramentoConta(StatusEncerramentoConta Status, ResumoEncerramentoConta? Pendencias = null);

public interface IEncerramentoConta
{
    Task<ResumoEncerramentoConta> AvaliarAsync(Guid usuario, CancellationToken ct);
    Task<PedidoEncerramentoConta?> SolicitarAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<PedidoEncerramentoConta>> ListarAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<PedidoEncerramentoConta?> ObterAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<StatusEncerramentoConta> CancelarAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<IReadOnlyList<VidaDoTitular>> VidasPendentesAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<PendenciasFinanceirasConta> FinanceiroAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<EventoEncerramentoConta>?> HistoricoAsync(Guid usuario, Guid id, CancellationToken ct);
    Task<ResultadoEncerramentoConta> ConfirmarAsync(Guid usuario, Guid sessao, Guid id, string senha, CancellationToken ct);
    Task<IReadOnlyList<PedidoEncerramentoAdministrativo>?> ListarAdministrativoAsync(Guid operador, string? status,
        int pagina, CancellationToken ct);
}
