using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Admin;

public sealed record ParametroAdministrativo(string Chave, string Nome, string? Descricao, int? Valor, bool Editavel,
    bool Ativo, DateTime? DataAlteracao, byte[] VersaoRegistro);

public sealed class AtualizarParametroAdministrativo
{
    [Required]
    public int? Valor { get; init; }

    [Required, MinLength(8), MaxLength(8)]
    public byte[] VersaoRegistro { get; init; } = [];

    [Required, StringLength(500)]
    public string Motivo { get; init; } = "";
}

public enum ResultadoParametroAdministrativo { Sucesso, Proibido, NaoEncontrado, Invalido, Conflito }

public sealed record RevisaoParametroAdministrativo(long AuditoriaId, Guid? OperadorUsuarioId,
    int? ValorAnterior, int? ValorNovo, string? Motivo, DateTime DataAlteracao, long? AuditoriaOrigemId);

public sealed class RestaurarParametroAdministrativo
{
    [Required, MinLength(8), MaxLength(8)]
    public byte[] VersaoRegistro { get; init; } = [];

    [Required, StringLength(500)]
    public string Motivo { get; init; } = "";
}
