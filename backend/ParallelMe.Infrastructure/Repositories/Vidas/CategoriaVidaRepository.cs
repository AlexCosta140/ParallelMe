using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace ParallelMe.Infrastructure.Repositories.Vidas;
public sealed class CategoriaVidaRepository(ParallelMeDbContext db, IParametroSistemaService parametros) : ICategoriaVidaRepository
{
 private static string Chave => CategoriaLimite.Chave;
 private IQueryable<Usuario> Elegiveis(Guid id)
 {
  var agora = DateTime.UtcNow;
  return db.Usuarios.Where(u => u.UsuarioId == id && u.StatusConta == StatusContaEnum.Ativa && u.EmailConfirmado && (u.BloqueadoAte == null || u.BloqueadoAte <= agora) && u.Credencial != null && !u.Credencial.ExigirTrocaSenha);
 }
 private IQueryable<CategoriaVida> Visiveis(Guid id) => db.CategoriasVida.AsNoTracking().Where(c => Elegiveis(id).Any() && (c.UsuarioId == id || (c.UsuarioId == null && c.EhSistema && c.Ativa)));
 private static CategoriaVidaResponse Map(CategoriaVida c) => new(c.CategoriaVidaId, c.Nome, c.Descricao, c.Icone, c.Cor, c.OrdemExibicao, c.EhSistema, c.Ativa, DateTime.SpecifyKind(c.DataCriacao, DateTimeKind.Utc), c.DataAlteracao.HasValue ? DateTime.SpecifyKind(c.DataAlteracao.Value, DateTimeKind.Utc) : null);
 public async Task<IReadOnlyList<CategoriaVidaResponse>?> ListarAsync(Guid usuarioId, bool incluirInativas, CancellationToken ct = default)
 {
  if (!await Elegiveis(usuarioId).AnyAsync(ct)) return null;
  var itens = await Visiveis(usuarioId).Where(c => incluirInativas || c.Ativa).OrderByDescending(c => c.EhSistema).ThenBy(c => c.OrdemExibicao).ThenBy(c => c.Nome).ThenBy(c => c.CategoriaVidaId).ToListAsync(ct);
  return await Elegiveis(usuarioId).AnyAsync(ct) ? itens.Select(Map).ToArray() : null;
 }
 public async Task<CategoriaVidaResponse?> ObterAsync(Guid usuarioId, Guid id, CancellationToken ct = default)
 {
  if (!await Elegiveis(usuarioId).AnyAsync(ct)) return null;
  var c = await Visiveis(usuarioId).SingleOrDefaultAsync(c => c.CategoriaVidaId == id, ct);
  return c is null || !await Elegiveis(usuarioId).AnyAsync(ct) ? null : Map(c);
 }
 public async Task<ResultadoCategoria> AplicarAsync(Guid usuarioId, Guid id, OperacaoCategoria operacao, CategoriaVidaRequest? dados, CancellationToken ct = default)
 {
  if (db.ChangeTracker.HasChanges() || db.Database.CurrentTransaction != null || System.Transactions.Transaction.Current != null) throw new InvalidOperationException("Operação requer transação própria e contexto sem alterações pendentes.");
  await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
  var usuario = await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {usuarioId}").AsNoTracking().SingleOrDefaultAsync(ct);
  if (usuario is null || !await Elegiveis(usuarioId).AnyAsync(ct)) return new(StatusOperacaoCategoria.NaoEncontrado);
  var criar = operacao == OperacaoCategoria.Criar;
  var c = criar ? new CategoriaVida { CategoriaVidaId = Guid.NewGuid(), UsuarioId = usuarioId, Ativa = true, DataCriacao = DateTime.UtcNow } : await db.CategoriasVida.AsNoTracking().SingleOrDefaultAsync(x => x.CategoriaVidaId == id && x.UsuarioId == usuarioId && !x.EhSistema, ct);
  if (c is null) return new(StatusOperacaoCategoria.NaoEncontrado);
  if ((operacao == OperacaoCategoria.Reativar && c.Ativa) || (operacao == OperacaoCategoria.Desativar && !c.Ativa)) return new(StatusOperacaoCategoria.Sucesso, c.CategoriaVidaId);
  if (criar || operacao == OperacaoCategoria.Reativar)
  {
   var p = await parametros.ObterObrigatoriosAsync(new[] { Chave }, ct);
   var limite = p.ObterInteiro(Chave);
   if (!CategoriaLimite.Aceita(limite)) throw new ParametroSistemaIndisponivelException("Limite de categorias inválido.");
   if (await db.CategoriasVida.CountAsync(x => x.UsuarioId == usuarioId && x.Ativa, ct) >= limite) return new(StatusOperacaoCategoria.LimiteAtingido);
  }
  if (criar || operacao == OperacaoCategoria.Editar || operacao == OperacaoCategoria.Reativar)
  {
   var nome = operacao == OperacaoCategoria.Reativar ? c.Nome : dados!.Nome;
   if (await db.CategoriasVida.AnyAsync(x => x.CategoriaVidaId != c.CategoriaVidaId && (x.UsuarioId == null || x.UsuarioId == usuarioId) && x.Nome == nome, ct)) return new(StatusOperacaoCategoria.ConflitoNome);
  }
  if (criar || operacao == OperacaoCategoria.Editar)
  {
   c.Nome = dados!.Nome; c.Descricao = dados.Descricao; c.Icone = dados.Icone; c.Cor = dados.Cor; c.OrdemExibicao = dados.OrdemExibicao;
  }
  else c.Ativa = operacao == OperacaoCategoria.Reativar;
  if (criar) { db.CategoriasVida.Add(c); try { await db.SaveChangesAsync(ct); } finally { db.Entry(c).State = EntityState.Detached; } }
  else
  {
   var agora = DateTime.UtcNow;
   var afetados = await db.CategoriasVida.Where(x => x.CategoriaVidaId == c.CategoriaVidaId && x.UsuarioId == usuarioId && !x.EhSistema).ExecuteUpdateAsync(b => b.SetProperty(x => x.Nome, c.Nome).SetProperty(x => x.Descricao, c.Descricao).SetProperty(x => x.Icone, c.Icone).SetProperty(x => x.Cor, c.Cor).SetProperty(x => x.OrdemExibicao, c.OrdemExibicao).SetProperty(x => x.Ativa, c.Ativa).SetProperty(x => x.DataAlteracao, (DateTime?)agora), ct);
   if (afetados == 0) return new(StatusOperacaoCategoria.NaoEncontrado);
   if (afetados != 1) throw new InvalidOperationException("Quantidade inesperada de categorias atualizadas.");
  }
  await tx.CommitAsync(ct);
  return new(StatusOperacaoCategoria.Sucesso, c.CategoriaVidaId);
 }
}
