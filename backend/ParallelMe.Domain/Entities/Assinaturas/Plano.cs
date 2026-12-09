namespace ParallelMe.Domain.Entities.Assinaturas;

public sealed class Plano
{
    public Guid PlanoId { get; set; }
    public string CodigoPlano { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public decimal? ValorMensal { get; set; }
    public string Moeda { get; set; } = "BRL";
    public short QuantidadeVidasIncluidas { get; set; } = 2;
    public bool Ativo { get; set; } = true;
    public bool DisponivelParaVenda { get; set; }
    public short OrdemExibicao { get; set; }
    public DateTime DataCriacao { get; set; }
    public DateTime? DataAlteracao { get; set; }
}
