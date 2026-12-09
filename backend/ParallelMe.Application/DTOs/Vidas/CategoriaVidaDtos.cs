using System.Text.Json.Serialization;
namespace ParallelMe.Application.DTOs.Vidas;
public sealed record CategoriaVidaResponse(Guid CategoriaVidaId, string Nome, string? Descricao, string? Icone, string? Cor, short OrdemExibicao, bool EhSistema, bool Ativa, DateTime DataCriacao, DateTime? DataAlteracao);
public sealed record CategoriaVidaRequest
{
 [JsonRequired] public string Nome { get; init; } = "";
 public string? Descricao { get; init; }
 public string? Icone { get; init; }
 public string? Cor { get; init; }
 public short OrdemExibicao { get; init; }
}
public enum OperacaoCategoria { Criar, Editar, Desativar, Reativar }
public enum StatusOperacaoCategoria { Sucesso, NaoEncontrado, ConflitoNome, LimiteAtingido }
public sealed record ResultadoCategoria(StatusOperacaoCategoria Status, Guid? Id = null);
