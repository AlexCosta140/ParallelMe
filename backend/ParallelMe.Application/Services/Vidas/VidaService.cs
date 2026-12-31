using System.Text.RegularExpressions;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Application.Services.Vidas;
public sealed class VidaService(IVidaRepository repo): IVidaService {
 private static void Validar(Guid id) { if(id==Guid.Empty) throw new DadosInvalidosException("Identificador inválido."); }
 public Task<VidaListaResponse?> ListarAsync(Guid usuarioId,VidaFiltro filtro,CancellationToken ct=default) {
  Validar(usuarioId);
  if(filtro is null || (filtro.SomenteProprias && filtro.SomenteCompartilhadas) || filtro.CategoriaVidaId==Guid.Empty) throw new DadosInvalidosException("Filtro inválido.");
  return repo.ListarAsync(usuarioId,filtro,ct);
 }
 public Task<VidaResponse?> ObterAsync(Guid usuarioId,Guid id,CancellationToken ct=default) { Validar(usuarioId); Validar(id); return repo.ObterAsync(usuarioId,id,ct); }
 public Task<ResultadoCriacaoVida> CriarAsync(Guid usuarioId,VidaRequest dados,CancellationToken ct=default) {
  Validar(usuarioId);
  return repo.CriarAsync(usuarioId,Normalizar(dados),ct);
 }
 private static string? Limpar(string? v,int max) { v=v?.Trim(); if(string.IsNullOrEmpty(v)) return null; if(v.Length>max || v.Contains('\0')) throw new DadosInvalidosException("Campo de vida inválido."); return v; }
 public Task<ResultadoEdicaoVida> EditarAsync(Guid usuarioId,Guid id,VidaEdicaoRequest dados,CancellationToken ct=default) {
  Validar(usuarioId); Validar(id);
  if(dados is null || dados.VersaoRegistro is null || dados.VersaoRegistro.Length!=8) throw new DadosInvalidosException("Versão inválida.");
  var n=Normalizar(new VidaRequest {Nome=dados.Nome,Descricao=dados.Descricao,CategoriaVidaId=dados.CategoriaVidaId,Icone=dados.Icone,Cor=dados.Cor});
  return repo.EditarAsync(usuarioId,id,dados with {Nome=n.Nome,Descricao=n.Descricao,CategoriaVidaId=n.CategoriaVidaId,Icone=n.Icone,Cor=n.Cor,VersaoRegistro=dados.VersaoRegistro.ToArray()},ct);
 }
 private static VidaRequest Normalizar(VidaRequest dados) {
  if(dados is null || dados.CategoriaVidaId==Guid.Empty ||
     dados.AlternativaOrigemId==Guid.Empty || dados.OperacaoOrigemId==Guid.Empty ||
     dados.AlternativaOrigemId.HasValue != dados.OperacaoOrigemId.HasValue) throw new DadosInvalidosException("Dados inválidos.");
  var nome=Limpar(dados.Nome,120); var cor=Limpar(dados.Cor,20);
  if(nome is null || (cor!=null && !Regex.IsMatch(cor,@"\A#[0-9a-fA-F]{6}\z"))) throw new DadosInvalidosException("Nome ou cor inválidos.");
  return dados with {Nome=nome,Descricao=Limpar(dados.Descricao,1000),Icone=Limpar(dados.Icone,100),Cor=cor?.ToUpperInvariant()};
 }

 public Task<ResultadoExclusaoVida> SolicitarExclusaoAsync(Guid usuarioId,Guid id,VidaExclusaoRequest dados,CancellationToken ct=default) { Validar(usuarioId); Validar(id); if(dados is null || string.IsNullOrWhiteSpace(dados.NomeConfirmacao) || dados.NomeConfirmacao.Length>120 || dados.NomeConfirmacao.Contains('\0') || dados.VersaoRegistro is null || dados.VersaoRegistro.Length!=8) throw new DadosInvalidosException("Confirmação ou versão inválida."); return repo.SolicitarExclusaoAsync(usuarioId,id,dados with {VersaoRegistro=dados.VersaoRegistro.ToArray()},ct); }
 public Task<VidaLixeiraListaResponse?> ListarLixeiraAsync(Guid usuarioId,CancellationToken ct=default) { Validar(usuarioId); return repo.ListarLixeiraAsync(usuarioId,ct); }
 public Task<VidaLixeiraResponse?> ObterLixeiraAsync(Guid usuarioId,Guid id,CancellationToken ct=default) { Validar(usuarioId); Validar(id); return repo.ObterLixeiraAsync(usuarioId,id,ct); }
 public Task<ResultadoRecuperacaoVida> RecuperarAsync(Guid usuarioId,Guid id,VidaRecuperacaoRequest dados,CancellationToken ct=default) { Validar(usuarioId); Validar(id); if(dados is null || dados.VersaoRegistro is null || dados.VersaoRegistro.Length!=8) throw new DadosInvalidosException("Versão inválida."); return repo.RecuperarAsync(usuarioId,id,dados with {VersaoRegistro=dados.VersaoRegistro.ToArray()},ct); }

 public Task<VidaCapacidadeResponse?> ObterCapacidadeAsync(Guid usuarioId,CancellationToken ct=default){Validar(usuarioId);return repo.ObterCapacidadeAsync(usuarioId,ct);}
 private static VidaAtivacaoRequest ValidarAtivacao(Guid uid,Guid id,VidaAtivacaoRequest dados){Validar(uid);Validar(id);if(dados is null || dados.VersaoRegistro is null || dados.VersaoRegistro.Length!=8)throw new DadosInvalidosException("Versão inválida.");return dados with {VersaoRegistro=dados.VersaoRegistro.ToArray()};}
 public Task<ResultadoAtivacaoVida> InativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>repo.InativarAsync(usuarioId,id,ValidarAtivacao(usuarioId,id,dados),ct);
 public Task<ResultadoAtivacaoVida> ReativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>repo.ReativarAsync(usuarioId,id,ValidarAtivacao(usuarioId,id,dados),ct);
}
