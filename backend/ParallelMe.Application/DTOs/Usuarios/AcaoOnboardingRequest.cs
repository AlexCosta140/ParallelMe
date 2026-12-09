using System.Text.Json.Serialization;
namespace ParallelMe.Application.DTOs.Usuarios;
public sealed class AcaoOnboardingRequest
{
    [JsonRequired] public string Acao { get; init; } = "";
    public int? QuantidadeReaberturasEsperada { get; init; }
}
