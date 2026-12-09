using System.Text.Json;
namespace ParallelMe.Application.DTOs.Usuarios;
public sealed record EtapaOnboardingResponse(int EtapaOnboardingId, string Codigo, string Nome, string? Descricao, JsonElement? Conteudo, string Versao, short OrdemExibicao, bool Obrigatoria, bool PermitePular, string Status, DateTime? DataInicio, DateTime? DataConclusao, DateTime? DataIgnorada, DateTime? DataReabertura, short QuantidadeReaberturas);
public sealed record OnboardingUsuarioResponse(bool Concluido, int TotalEtapas, int TotalObrigatorias, int TotalConcluidas, int TotalIgnoradas, int TotalObrigatoriasConcluidas, int PercentualProgresso, IReadOnlyList<EtapaOnboardingResponse> Etapas);
public enum ResultadoAcaoOnboarding { Sucesso, NaoEncontrado, Conflito }
