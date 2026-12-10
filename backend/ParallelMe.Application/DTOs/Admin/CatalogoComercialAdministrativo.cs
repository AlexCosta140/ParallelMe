using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ParallelMe.Application.DTOs.Admin;

public sealed record PlanoAdministrativo(Guid PlanoId, string CodigoPlano, string Nome, string? Descricao,
    decimal? ValorMensal, string Moeda, short QuantidadeVidasIncluidas, bool Ativo, bool DisponivelParaVenda,
    short OrdemExibicao, byte[] VersaoCatalogo);

public sealed record PacoteCreditoAdministrativo(Guid PacoteCreditoId, string Nome, string? Descricao,
    long QuantidadeCreditos, decimal Valor, string Moeda, bool Ativo, byte[] VersaoCatalogo);

public sealed record PacoteEspacoAdministrativo(int PacoteEspacoId, string Codigo, string Nome, string? Descricao,
    long EspacoBytes, decimal ValorMensal, bool Ativo, bool DisponivelParaVenda, byte[] VersaoCatalogo);

public sealed record EditarPlanoComercial(
    [Required, StringLength(100)] string Nome,
    [StringLength(1000)] string? Descricao,
    [property: JsonRequired] decimal? ValorMensal,
    [Required] short? OrdemExibicao,
    [Required, Length(8, 8)] byte[] VersaoCatalogo);

public sealed record AlterarVendaPlano(
    [Required] bool? DisponivelParaVenda,
    [Required, Length(8, 8)] byte[] VersaoCatalogo);

public sealed record DadosPacoteCredito(
    [Required, StringLength(120)] string Nome,
    [StringLength(500)] string? Descricao,
    [Required, Range(typeof(long), "1", "9223372036854775807")] long? QuantidadeCreditos,
    [Required] decimal? Valor,
    [Required] bool? Ativo,
    [Length(8, 8)] byte[]? VersaoCatalogo);

public sealed record CriarPacoteEspaco(
    [Required, StringLength(40), RegularExpression("[A-Za-z0-9][A-Za-z0-9_.-]*")] string Codigo,
    [Required, StringLength(120)] string Nome,
    [StringLength(500)] string? Descricao,
    [Required, Range(typeof(long), "1", "9223372036854775807")] long? EspacoBytes,
    [Required] decimal? ValorMensal,
    [Required] bool? Ativo,
    [Required] bool? DisponivelParaVenda);

public sealed record EditarPacoteEspaco(
    [Required, StringLength(120)] string Nome,
    [StringLength(500)] string? Descricao,
    [Required] decimal? ValorMensal,
    [Required] bool? Ativo,
    [Required] bool? DisponivelParaVenda,
    [Required, Length(8, 8)] byte[] VersaoCatalogo);
