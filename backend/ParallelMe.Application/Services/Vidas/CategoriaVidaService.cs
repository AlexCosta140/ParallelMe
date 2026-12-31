using System.Text.RegularExpressions;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Vidas;
public sealed class CategoriaVidaService(ICategoriaVidaRepository repo) : ICategoriaVidaService
{
 public Task<IReadOnlyList<CategoriaVidaResponse>?> ListarAsync(Guid usuarioId, bool incluirInativas, CancellationToken ct = default) { Validar(usuarioId); return repo.ListarAsync(usuarioId, incluirInativas, ct); }
 public Task<CategoriaVidaResponse?> ObterAsync(Guid usuarioId, Guid id, CancellationToken ct = default) { Validar(usuarioId); Validar(id); return repo.ObterAsync(usuarioId, id, ct); }
 public Task<ResultadoCategoria> AplicarAsync(Guid usuarioId, Guid id, OperacaoCategoria operacao, CategoriaVidaRequest? dados, CancellationToken ct = default)
 {
  if (!Enum.IsDefined(operacao) || usuarioId == Guid.Empty || (operacao != OperacaoCategoria.Criar && id == Guid.Empty)) throw new DadosInvalidosException("Operação inválida.");
  if (operacao is OperacaoCategoria.Criar or OperacaoCategoria.Editar)
  {
   if (dados is null) throw new DadosInvalidosException("Informe os dados da categoria.");
   dados = Normalizar(dados);
  }
  return repo.AplicarAsync(usuarioId, id, operacao, dados, ct);
 }
 public static CategoriaVidaRequest Normalizar(CategoriaVidaRequest dados)
 {
  var nome = Limpar(dados.Nome, 80);
  var cor = Limpar(dados.Cor, 20);
  if (nome is null || (cor != null && !Regex.IsMatch(cor, @"\A#[0-9a-fA-F]{6}\z"))) throw new DadosInvalidosException("Nome ou cor inválidos.");
  return dados with { Nome = nome, Descricao = Limpar(dados.Descricao, 500), Icone = Limpar(dados.Icone, 100), Cor = cor?.ToUpperInvariant() };
 }
 private static void Validar(Guid id)
 {
  if (id == Guid.Empty) throw new DadosInvalidosException("Identificador inválido.");
 }
 private static string? Limpar(string? valor, int max)
 {
  valor = valor?.Trim();
  if (string.IsNullOrEmpty(valor)) return null;
  if (valor.Length > max || valor.Contains('\0')) throw new DadosInvalidosException("Campo de categoria inválido.");
  return valor;
 }
}
