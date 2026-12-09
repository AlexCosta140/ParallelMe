using System.Text.Json.Serialization;
namespace ParallelMe.Application.DTOs.Usuarios;
public sealed class AtualizarPreferenciasUsuarioRequest
{
    [JsonRequired]
    public string TemaAplicativo { get; init; } = string.Empty;
    [JsonRequired]
    public string Idioma { get; init; } = string.Empty;
    [JsonRequired]
    public bool FusoHorarioAutomatico { get; init; }
    public string? FusoHorarioId { get; init; }
    [JsonRequired]
    public string FormatoData { get; init; } = string.Empty;
    [JsonRequired]
    public byte FormatoRelogio { get; init; }
    [JsonRequired]
    public bool AltoContraste { get; init; }
    [JsonRequired]
    public bool MovimentoReduzido { get; init; }
    [JsonRequired]
    public decimal EscalaTexto { get; init; }
    [JsonRequired]
    public bool LeitorTelaAprimorado { get; init; }
}
