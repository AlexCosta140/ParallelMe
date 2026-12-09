namespace ParallelMe.Domain.Entities.Assinaturas;

public sealed class Assinatura
{
    public Guid AssinaturaId { get; set; }
    public Guid UsuarioId { get; set; }
    public Guid PlanoId { get; set; }
    public string StatusAssinatura { get; set; } = "PENDENTE";
    public string? ProvedorPagamento { get; set; }
    public string? ClientePagamentoRef { get; set; }
    public string? AssinaturaPagamentoRef { get; set; }
    public DateTime DataContratacao { get; set; }
    public DateTime? DataInicioVigencia { get; set; }
    public DateTime? DataFimPeriodoAtual { get; set; }
    public byte? DiaCobrancaOriginal { get; set; }
    public bool RenovacaoAutomatica { get; set; } = true;
    public bool CancelamentoAgendado { get; set; }
    public DateTime? DataSolicitacaoCancelamento { get; set; }
    public DateTime? DataCancelamentoEfetivo { get; set; }
    public DateTime? DataSuspensao { get; set; }
    public string? MotivoSuspensao { get; set; }
    public DateTime? DataReativacao { get; set; }
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
    public DateTime? DataFimToleranciaPagamento { get; set; }
}
