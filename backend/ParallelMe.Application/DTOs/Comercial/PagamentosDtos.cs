using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Comercial;

public sealed class CheckoutRequest
{
    [Required, RegularExpression("^(ASSINATURA|CREDITOS)$")]
    public string Tipo { get; init; } = "";

    public Guid ProdutoId { get; init; }
    public Guid Idempotencia { get; init; }
}

public sealed class EstornoRequest
{
    [Range(typeof(decimal), "0.01", "9999999999.99")]
    public decimal Valor { get; init; }

    public Guid Idempotencia { get; init; }

    [StringLength(500)]
    public string? Motivo { get; init; }
}

public sealed record CheckoutResponse(Guid TransacaoId, string Status, decimal Valor, string Moeda,
    string? UrlCheckout, DateTime? DataExpiracao)
{
    public bool Simulado { get; init; }
}
public sealed record EstornoResponse(Guid ReembolsoId, string Status, decimal Valor);
public enum ResultadoFinanceiro { Sucesso, NaoEncontrado, Conflito, Proibido }
