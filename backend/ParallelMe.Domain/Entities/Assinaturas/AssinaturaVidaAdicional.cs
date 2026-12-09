namespace ParallelMe.Domain.Entities.Assinaturas;

public sealed class AssinaturaVidaAdicional
{
    public Guid AssinaturaVidaAdicionalId { get; set; }
    public Guid AssinaturaId { get; set; }
    public string StatusAdicional { get; set; } = "PENDENTE";
    public decimal ValorMensal { get; set; }
    public string Moeda { get; set; } = "BRL";
    public DateTime? DataInicioVigencia { get; set; }
    public DateTime? DataFimVigencia { get; set; }
    public bool CancelamentoAgendado { get; set; }
    public DateTime? DataSolicitacaoCancelamento { get; set; }
    public DateTime? DataCancelamentoEfetivo { get; set; }
    public string? ReferenciaPagamento { get; set; }
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
}
