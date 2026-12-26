using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Abstractions.Vidas;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Infrastructure.Data;
namespace ParallelMe.Infrastructure.Repositories.Vidas;
public sealed class VidaRepository(ParallelMeDbContext db, CalculadorCapacidadeVida calculador, IParametroSistemaService parametros): IVidaRepository {
 private SegurancaVida Seguranca => new(db);



 private Task<VidaCapacidadeResponse> Capacidade(Guid id,CancellationToken ct)=>calculador.CalcularAsync(id,ct);
 public async Task<VidaCapacidadeResponse?> ObterCapacidadeAsync(Guid usuarioId,CancellationToken ct=default){if(!await Seguranca.Elegiveis(usuarioId).AnyAsync(ct))return null;var r=await Capacidade(usuarioId,ct);return await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)?r:null;}
 private async Task<VidaResponse[]> Consultar(Guid uid,VidaFiltro filtro,Guid? id,CancellationToken ct) {
  var origens = db.Database.SqlQuery<Guid>($"SELECT VidaId AS [Value] FROM vidas.OrigensAlternativa");
  var itens=await (from p in Seguranca.Participacoes(uid)
   join v in db.Vidas.AsNoTracking() on p.VidaId equals v.VidaId
   join c in db.CategoriasVida.AsNoTracking() on v.CategoriaVidaId equals (Guid?)c.CategoriaVidaId into cats
   from c in cats.DefaultIfEmpty()
   where Seguranca.Elegiveis(uid).Any() && (p.Papel==PapelParticipanteVidaEnum.Proprietario || p.Papel==PapelParticipanteVidaEnum.Editor || p.Papel==PapelParticipanteVidaEnum.Leitor)
   && (v.StatusVida==StatusVidaEnum.Ativa || (filtro.IncluirInativas && v.StatusVida==StatusVidaEnum.Inativa && p.Papel==PapelParticipanteVidaEnum.Proprietario))
   && (!id.HasValue || v.VidaId==id.Value)
   && (!filtro.SomenteProprias || p.Papel==PapelParticipanteVidaEnum.Proprietario)
   && (!filtro.SomenteCompartilhadas || p.Papel!=PapelParticipanteVidaEnum.Proprietario)
   && (!filtro.CategoriaVidaId.HasValue || v.CategoriaVidaId==filtro.CategoriaVidaId)
   orderby v.DataCriacao descending,v.VidaId
   select new {V=v,Papel=p.Papel,C=c,
       Derivada=p.Papel==PapelParticipanteVidaEnum.Proprietario && origens.Contains(v.VidaId)}).ToListAsync(ct);
  return itens.Select(x=>new VidaResponse(x.V.VidaId,x.V.Nome,x.V.Descricao,x.C==null?null:new VidaCategoriaResponse(x.C.CategoriaVidaId,x.C.Nome,x.C.Ativa),x.V.ImagemCapaUrl,x.V.Icone,x.V.Cor,(byte)x.V.StatusVida,(byte)x.Papel,x.Papel==PapelParticipanteVidaEnum.Proprietario,DateTime.SpecifyKind(x.V.DataCriacao,DateTimeKind.Utc),x.V.DataAlteracao.HasValue?DateTime.SpecifyKind(x.V.DataAlteracao.Value,DateTimeKind.Utc):null,x.V.VersaoRegistro,x.Derivada)).ToArray();
 }
 public async Task<VidaListaResponse?> ListarAsync(Guid usuarioId,VidaFiltro filtro,CancellationToken ct=default) {
  if(!await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)) return null;
  var vidas=await Consultar(usuarioId,filtro,null,ct);
  var capacidade=await Capacidade(usuarioId,ct);
  return await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)?new(capacidade,vidas):null;
 }
 public async Task<VidaResponse?> ObterAsync(Guid usuarioId, Guid id, CancellationToken ct = default)
 {
  var vida = (await Consultar(usuarioId, new VidaFiltro(IncluirInativas: true), id, ct)).SingleOrDefault();
  if (vida is not { DerivadaDeAlternativa: true }) return vida;

  var origensDoUsuario = db.Database.SqlQuery<Guid>($"""
      SELECT o.VidaOrigemId AS [Value]
      FROM vidas.OrigensAlternativa o
      JOIN vidas.AlternativasBifurcacao a ON a.AlternativaId = o.AlternativaId
      WHERE o.VidaId = {id} AND a.UsuarioId = {usuarioId}
      """);
  var participacoes = Seguranca.Participacoes(usuarioId);
  var elegivel = Seguranca.Elegiveis(usuarioId);
  var origem = await db.Vidas.AsNoTracking()
      .Where(v => origensDoUsuario.Contains(v.VidaId) &&
          v.StatusVida == StatusVidaEnum.Ativa && elegivel.Any() &&
          participacoes.Any(p => p.VidaId == v.VidaId &&
              (p.Papel == PapelParticipanteVidaEnum.Proprietario ||
               p.Papel == PapelParticipanteVidaEnum.Editor ||
               p.Papel == PapelParticipanteVidaEnum.Leitor)) &&
          participacoes.Any(p => p.VidaId == id &&
              p.Papel == PapelParticipanteVidaEnum.Proprietario))
      .Select(v => new VidaOrigemResponse(v.VidaId, v.Nome))
      .SingleOrDefaultAsync(ct);
  return vida with { Origem = origem };
 }
 public async Task<ResultadoCriacaoVida> CriarAsync(Guid usuarioId,VidaRequest dados,CancellationToken ct=default) {
  Seguranca.ValidarTransacao();
  await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  var u=await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {usuarioId}").AsNoTracking().SingleOrDefaultAsync(ct);
  if(u is null || !await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)) return new(StatusCriacaoVida.NaoEncontrado);
  Guid? vidaOrigem = null;
  if (dados.AlternativaOrigemId is Guid alternativa && dados.OperacaoOrigemId is Guid operacao)
  {
   var origem = await db.Database.SqlQuery<Guid>($"""
       SELECT b.VidaId AS [Value]
       FROM vidas.AlternativasBifurcacao a
       JOIN vidas.Bifurcacoes b ON b.BifurcacaoId = a.BifurcacaoId
       WHERE a.AlternativaId = {alternativa} AND a.UsuarioId = {usuarioId}
             AND b.UsuarioId = {usuarioId}
       """).SingleOrDefaultAsync(ct);
   var podeUsarOrigem = origem != Guid.Empty &&
       await Seguranca.VidasAcessiveis(usuarioId, origem).AnyAsync(ct) &&
       await Seguranca.Participantes(usuarioId, origem)
           .AnyAsync(participacao => participacao.Papel == PapelParticipanteVidaEnum.Proprietario ||
                          participacao.Papel == PapelParticipanteVidaEnum.Editor, ct);
   if (!podeUsarOrigem) return new(StatusCriacaoVida.NaoEncontrado);

   var vidasDaOperacao = db.Database.SqlQuery<Guid>($"""
       SELECT VidaId AS [Value] FROM vidas.OrigensAlternativa
       WHERE OperacaoId = {operacao} AND AlternativaId = {alternativa}
       """);
   var anterior = await Seguranca.Participacoes(usuarioId)
       .Where(participacao => participacao.Papel == PapelParticipanteVidaEnum.Proprietario && vidasDaOperacao.Contains(participacao.VidaId))
       .Select(participacao => participacao.VidaId).SingleOrDefaultAsync(ct);
   if (anterior != Guid.Empty) return new(StatusCriacaoVida.Sucesso, anterior);
   if (await db.Database.SqlQuery<Guid>($"""
       SELECT VidaId AS [Value] FROM vidas.OrigensAlternativa WHERE OperacaoId = {operacao}
       """).AnyAsync(ct)) return new(StatusCriacaoVida.NaoEncontrado);

   vidaOrigem = origem;
  }
  if(dados.CategoriaVidaId.HasValue && !await db.CategoriasVida.AnyAsync(c=>c.CategoriaVidaId==dados.CategoriaVidaId && c.Ativa && ((c.EhSistema && c.UsuarioId==null)||(!c.EhSistema && c.UsuarioId==usuarioId)),ct)) return new(StatusCriacaoVida.CategoriaIndisponivel);
  var cap=await Capacidade(usuarioId,ct);
  if(!cap.Disponivel) return new(StatusCriacaoVida.CapacidadeIndisponivel);
  if(!cap.PodeCriarVida) return new(StatusCriacaoVida.LimiteAtingido);
  var agora=DateTime.UtcNow;
  var v=new Vida {VidaId=Guid.NewGuid(),Nome=dados.Nome,Descricao=dados.Descricao,CategoriaVidaId=dados.CategoriaVidaId,Icone=dados.Icone,Cor=dados.Cor,StatusVida=StatusVidaEnum.Ativa,DataCriacao=agora};
  var p=new ParticipanteVida {ParticipanteId=Guid.NewGuid(),VidaId=v.VidaId,UsuarioId=usuarioId,Papel=PapelParticipanteVidaEnum.Proprietario,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=agora};
  var h=new ParticipanteVidaHistorico {VidaId=v.VidaId,UsuarioAfetadoId=usuarioId,UsuarioResponsavelId=usuarioId,TipoEvento=TipoEventoParticipanteVidaEnum.ProprietarioInicialCriado,PapelNovo=PapelParticipanteVidaEnum.Proprietario,DataEvento=agora};
  try {
   db.Vidas.Add(v);
   db.ParticipantesVida.Add(p);
   db.ParticipantesVidaHistorico.Add(h);
   await db.SaveChangesAsync(ct);
   if (vidaOrigem is Guid origem)
    await db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT vidas.OrigensAlternativa (VidaId, VidaOrigemId, AlternativaId, OperacaoId)
        VALUES ({v.VidaId}, {origem}, {dados.AlternativaOrigemId}, {dados.OperacaoOrigemId})
        """, ct);
   await tx.CommitAsync(ct);
  }
  finally { db.Entry(h).State=EntityState.Detached; db.Entry(p).State=EntityState.Detached; db.Entry(v).State=EntityState.Detached; }
  return new(StatusCriacaoVida.Sucesso,v.VidaId);
 }
 public async Task<ResultadoEdicaoVida> EditarAsync(Guid usuarioId,Guid id,VidaEdicaoRequest dados,CancellationToken ct=default) {
  Seguranca.ValidarTransacao();
  await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  var u=await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {usuarioId}").AsNoTracking().SingleOrDefaultAsync(ct);
  if(u is null || !await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)) return new(StatusEdicaoVida.NaoEncontrado);
  var p=await Seguranca.Participacoes(usuarioId).SingleOrDefaultAsync(x=>x.VidaId==id,ct);
  if(p is null) return new(StatusEdicaoVida.NaoEncontrado);
  var v=await db.Vidas.FromSqlInterpolated($"SELECT * FROM vidas.Vidas WITH (UPDLOCK, HOLDLOCK) WHERE VidaId = {id}").AsNoTracking().SingleOrDefaultAsync(ct);
  if(v is null || (v.StatusVida!=StatusVidaEnum.Ativa && v.StatusVida!=StatusVidaEnum.Inativa)) return new(StatusEdicaoVida.NaoEncontrado);
  if(p.Papel!=PapelParticipanteVidaEnum.Proprietario) {
   if(v.StatusVida==StatusVidaEnum.Ativa && (p.Papel==PapelParticipanteVidaEnum.Editor || p.Papel==PapelParticipanteVidaEnum.Leitor)) return new(StatusEdicaoVida.NaoPermitida);
   return new(StatusEdicaoVida.NaoEncontrado);
  }
  if(v.StatusVida==StatusVidaEnum.Inativa) return new(StatusEdicaoVida.Inativa);
  if(!v.VersaoRegistro.SequenceEqual(dados.VersaoRegistro)) return new(StatusEdicaoVida.VersaoDesatualizada);
  if(v.CategoriaVidaId!=dados.CategoriaVidaId && dados.CategoriaVidaId.HasValue && !await db.CategoriasVida.AnyAsync(c=>c.CategoriaVidaId==dados.CategoriaVidaId && c.Ativa && ((c.EhSistema && c.UsuarioId==null)||(!c.EhSistema && c.UsuarioId==usuarioId)),ct)) return new(StatusEdicaoVida.CategoriaIndisponivel);
  if(v.Nome!=dados.Nome || v.Descricao!=dados.Descricao || v.CategoriaVidaId!=dados.CategoriaVidaId || v.Icone!=dados.Icone || v.Cor!=dados.Cor) {
   // Attach only the fresh snapshot; do not overwrite unrelated fields.
   if(db.ChangeTracker.Entries<Vida>().Any(e=>e.Entity.VidaId==id)) throw new InvalidOperationException("Contexto já rastreia a vida.");
   db.Vidas.Attach(v);
   try {
    v.Nome=dados.Nome; v.Descricao=dados.Descricao; v.CategoriaVidaId=dados.CategoriaVidaId; v.Icone=dados.Icone; v.Cor=dados.Cor; v.DataAlteracao=DateTime.UtcNow;
    await db.SaveChangesAsync(ct);
   } catch(DbUpdateConcurrencyException) { return new(StatusEdicaoVida.VersaoDesatualizada); }
   finally { db.Entry(v).State=EntityState.Detached; }
  }
  var resposta=(await Consultar(usuarioId,new VidaFiltro(),id,ct)).SingleOrDefault();
  if(resposta is null) return new(StatusEdicaoVida.NaoEncontrado);
  await tx.CommitAsync(ct);
  return new(StatusEdicaoVida.Sucesso,resposta);
 }

 private static DateTime Utc(DateTime d)=>DateTime.SpecifyKind(d,DateTimeKind.Utc);
 private static VidaLixeiraResponse Lixeira(Vida v,DateTime agora)=>new(v.VidaId,v.Nome,v.Icone,v.Cor,Utc(v.SolicitacaoExclusaoEm!.Value),Utc(v.ExclusaoDefinitivaPrevistaEm!.Value),v.ExclusaoDefinitivaPrevistaEm.Value<=agora,v.VersaoRegistro);
 private IQueryable<Vida> LixeiraQuery(Guid uid)=>from p in Seguranca.Participacoes(uid) join v in db.Vidas.AsNoTracking() on p.VidaId equals v.VidaId where Seguranca.Elegiveis(uid).Any() && p.Papel==PapelParticipanteVidaEnum.Proprietario && v.StatusVida==StatusVidaEnum.ExclusaoSolicitada && v.ExclusaoSolicitadaPorUsuarioId==uid select v;
 public async Task<VidaLixeiraListaResponse?> ListarLixeiraAsync(Guid usuarioId,CancellationToken ct=default) { if(!await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)) return null; var itens=await LixeiraQuery(usuarioId).OrderByDescending(v=>v.SolicitacaoExclusaoEm).ThenBy(v=>v.VidaId).ToListAsync(ct); var agora=DateTime.UtcNow; return await Seguranca.Elegiveis(usuarioId).AnyAsync(ct)?new(itens.Select(v=>Lixeira(v,agora)).ToArray()):null; }
 public async Task<VidaLixeiraResponse?> ObterLixeiraAsync(Guid usuarioId,Guid id,CancellationToken ct=default) { var v=await LixeiraQuery(usuarioId).SingleOrDefaultAsync(v=>v.VidaId==id,ct); return v is null?null:Lixeira(v,DateTime.UtcNow); }



 public async Task<ResultadoExclusaoVida> SolicitarExclusaoAsync(Guid usuarioId,Guid id,VidaExclusaoRequest dados,CancellationToken ct=default) {
  Seguranca.ValidarTransacao(); await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  if(!await Seguranca.BloquearUsuario(usuarioId,ct)) return new(StatusExclusaoVida.NaoEncontrado);
  var v=await Seguranca.BloquearVida(id,ct); if(v is null) return new(StatusExclusaoVida.NaoEncontrado);
  var p=await Seguranca.Participacoes(usuarioId).SingleOrDefaultAsync(x=>x.VidaId==id,ct); if(p is null) return new(StatusExclusaoVida.NaoEncontrado);
  if(p.Papel!=PapelParticipanteVidaEnum.Proprietario) return new(v.StatusVida==StatusVidaEnum.Ativa && (p.Papel==PapelParticipanteVidaEnum.Editor || p.Papel==PapelParticipanteVidaEnum.Leitor)?StatusExclusaoVida.NaoPermitida:StatusExclusaoVida.NaoEncontrado);
  if(v.StatusVida==StatusVidaEnum.ExclusaoSolicitada && v.ExclusaoSolicitadaPorUsuarioId==usuarioId) return new(StatusExclusaoVida.JaSolicitada);
  if(v.StatusVida!=StatusVidaEnum.Ativa && v.StatusVida!=StatusVidaEnum.Inativa) return new(StatusExclusaoVida.NaoEncontrado);
  if(!v.VersaoRegistro.SequenceEqual(dados.VersaoRegistro)) return new(StatusExclusaoVida.VersaoDesatualizada);
  if(!string.Equals(v.Nome,dados.NomeConfirmacao,StringComparison.Ordinal)) return new(StatusExclusaoVida.NomeInvalido);
  const string chave="VIDAS.EXCLUSAO.PRAZO_RECUPERACAO_DIAS";
  var dias=(await parametros.ObterObrigatoriosAsync(new[]{chave},ct)).ObterInteiro(chave);
  var agora=DateTime.UtcNow; agora=agora.AddTicks(-(agora.Ticks%TimeSpan.TicksPerMillisecond));
  if(dias<=0 || dias>(DateTime.MaxValue-agora).TotalDays) throw new ParametroSistemaIndisponivelException("Prazo de recuperação inválido.");
  var convites=await db.ConvitesVida.AsNoTracking().Where(c=>c.VidaId==id && c.StatusConvite==StatusConviteVidaEnum.Pendente).ToListAsync(ct);
  if(db.ChangeTracker.Entries<Vida>().Any(e=>e.Entity.VidaId==id) || db.ChangeTracker.Entries<ConviteVida>().Any(e=>e.Entity.VidaId==id)) throw new InvalidOperationException("Contexto já rastreia registros da vida.");
  var historicos=new List<ParticipanteVidaHistorico>();
  try {
   db.Vidas.Attach(v); v.StatusVida=StatusVidaEnum.ExclusaoSolicitada; v.SolicitacaoExclusaoEm=agora; v.ExclusaoDefinitivaPrevistaEm=agora.AddDays(dias); v.ExclusaoSolicitadaPorUsuarioId=usuarioId; v.DataAlteracao=agora;
   foreach(var c in convites){db.ConvitesVida.Attach(c);c.StatusConvite=StatusConviteVidaEnum.Revogado;c.DataRevogacao=agora;var h=new ParticipanteVidaHistorico{VidaId=id,ConviteId=c.ConviteId,UsuarioAfetadoId=c.UsuarioConvidadoId,EmailAfetado=c.EmailDestino,UsuarioResponsavelId=usuarioId,TipoEvento=TipoEventoParticipanteVidaEnum.ConviteRevogado,DataEvento=agora};historicos.Add(h);db.ParticipantesVidaHistorico.Add(h);}
   await RevogacaoTransferenciaVida.AplicarAsync(db,id,null,usuarioId,MotivoCancelamentoTransferenciaVidaEnum.VidaEncaminhadaParaLixeira,agora,ct);
   await db.SaveChangesAsync(ct); var resposta=Lixeira(v,agora); await tx.CommitAsync(ct); return new(StatusExclusaoVida.Sucesso,resposta);
  } catch(DbUpdateConcurrencyException){return new(StatusExclusaoVida.VersaoDesatualizada);}
  finally {foreach(var h in historicos)db.Entry(h).State=EntityState.Detached;foreach(var c in convites)db.Entry(c).State=EntityState.Detached;db.Entry(v).State=EntityState.Detached;}
 }
 public async Task<ResultadoRecuperacaoVida> RecuperarAsync(Guid usuarioId,Guid id,VidaRecuperacaoRequest dados,CancellationToken ct=default) {
  Seguranca.ValidarTransacao(); await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  if(!await Seguranca.BloquearUsuario(usuarioId,ct)) return new(StatusRecuperacaoVida.NaoEncontrado);
  var v=await Seguranca.BloquearVida(id,ct); if(v is null || v.StatusVida==StatusVidaEnum.Excluida) return new(StatusRecuperacaoVida.NaoEncontrado);
  var p=await Seguranca.Participacoes(usuarioId).SingleOrDefaultAsync(x=>x.VidaId==id,ct); if(p is null || p.Papel!=PapelParticipanteVidaEnum.Proprietario) return new(StatusRecuperacaoVida.NaoEncontrado);
  if(v.StatusVida!=StatusVidaEnum.ExclusaoSolicitada) return new(StatusRecuperacaoVida.NaoPermitida);
  if(v.ExclusaoSolicitadaPorUsuarioId!=usuarioId) return new(StatusRecuperacaoVida.NaoEncontrado);
  if(!v.VersaoRegistro.SequenceEqual(dados.VersaoRegistro)) return new(StatusRecuperacaoVida.VersaoDesatualizada);
  if(v.ExclusaoDefinitivaPrevistaEm is null || v.ExclusaoDefinitivaPrevistaEm<=DateTime.UtcNow) return new(StatusRecuperacaoVida.PrazoExpirado);
  var cap=await Capacidade(usuarioId,ct); if(!cap.Disponivel) return new(StatusRecuperacaoVida.CapacidadeIndisponivel); if(!cap.PodeCriarVida) return new(StatusRecuperacaoVida.LimiteAtingido);
  var agora=DateTime.UtcNow; if(v.ExclusaoDefinitivaPrevistaEm<=agora) return new(StatusRecuperacaoVida.PrazoExpirado);
  if(db.ChangeTracker.Entries<Vida>().Any(e=>e.Entity.VidaId==id)) throw new InvalidOperationException("Contexto já rastreia a vida.");
  try {db.Vidas.Attach(v);v.StatusVida=StatusVidaEnum.Ativa;v.SolicitacaoExclusaoEm=null;v.ExclusaoDefinitivaPrevistaEm=null;v.ExclusaoSolicitadaPorUsuarioId=null;v.DataInativacao=null;v.DataAlteracao=agora;await db.SaveChangesAsync(ct);var resposta=(await Consultar(usuarioId,new VidaFiltro(),id,ct)).SingleOrDefault();if(resposta is null)return new(StatusRecuperacaoVida.NaoEncontrado);await tx.CommitAsync(ct);return new(StatusRecuperacaoVida.Sucesso,resposta);}
  catch(DbUpdateConcurrencyException){return new(StatusRecuperacaoVida.VersaoDesatualizada);} finally{db.Entry(v).State=EntityState.Detached;}
 }

 public Task<ResultadoAtivacaoVida> InativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>AlterarAtivacao(usuarioId,id,dados,false,ct);
 public Task<ResultadoAtivacaoVida> ReativarAsync(Guid usuarioId,Guid id,VidaAtivacaoRequest dados,CancellationToken ct=default)=>AlterarAtivacao(usuarioId,id,dados,true,ct);
 private async Task<ResultadoAtivacaoVida> AlterarAtivacao(Guid uid,Guid id,VidaAtivacaoRequest dados,bool ativar,CancellationToken ct){
  Seguranca.ValidarTransacao();await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  if(!await Seguranca.BloquearUsuario(uid,ct))return new(StatusAtivacaoVida.NaoEncontrado);
  var v=await Seguranca.BloquearVida(id,ct);if(v is null || v.StatusVida is not (StatusVidaEnum.Ativa or StatusVidaEnum.Inativa))return new(StatusAtivacaoVida.NaoEncontrado);
  var p=await Seguranca.Participacoes(uid).SingleOrDefaultAsync(x=>x.VidaId==id,ct);if(p is null)return new(StatusAtivacaoVida.NaoEncontrado);
  if(p.Papel!=PapelParticipanteVidaEnum.Proprietario)return new(v.StatusVida==StatusVidaEnum.Ativa?StatusAtivacaoVida.NaoPermitida:StatusAtivacaoVida.NaoEncontrado);
  if(v.StatusVida!=(ativar?StatusVidaEnum.Inativa:StatusVidaEnum.Ativa))return new(StatusAtivacaoVida.EstadoInvalido);
  if(!v.VersaoRegistro.SequenceEqual(dados.VersaoRegistro))return new(StatusAtivacaoVida.VersaoDesatualizada);
  if(ativar){var cap=await Capacidade(uid,ct);if(!cap.Disponivel)return new(StatusAtivacaoVida.CapacidadeIndisponivel);if(!cap.PodeCriarVida)return new(StatusAtivacaoVida.LimiteAtingido);}
  if(db.ChangeTracker.Entries<Vida>().Any(e=>e.Entity.VidaId==id))throw new InvalidOperationException("Contexto já rastreia a vida.");
  try{db.Vidas.Attach(v);var agora=DateTime.UtcNow;v.StatusVida=ativar?StatusVidaEnum.Ativa:StatusVidaEnum.Inativa;v.DataInativacao=ativar?null:agora;v.DataAlteracao=agora;if(!ativar)await RevogacaoTransferenciaVida.AplicarAsync(db,id,null,uid,MotivoCancelamentoTransferenciaVidaEnum.VidaInativada,agora,ct);await db.SaveChangesAsync(ct);var resposta=(await Consultar(uid,new VidaFiltro(IncluirInativas:true),id,ct)).SingleOrDefault();if(resposta is null)return new(StatusAtivacaoVida.NaoEncontrado);await tx.CommitAsync(ct);return new(StatusAtivacaoVida.Sucesso,resposta);}catch(DbUpdateConcurrencyException){return new(StatusAtivacaoVida.VersaoDesatualizada);}finally{db.Entry(v).State=EntityState.Detached;}
 }
 // Uso interno, sem endpoint público. O módulo financeiro deverá coordenar a alteração contratual.
 public async Task<ResultadoAdequacaoVida> AdequarExcedentesAsync(Guid uid,IReadOnlyCollection<Guid>? manter=null,CancellationToken ct=default){
  Seguranca.ValidarTransacao();await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  var usuario=await db.Usuarios.FromSqlInterpolated($"SELECT * FROM usuarios.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE UsuarioId = {uid}").AsNoTracking().SingleOrDefaultAsync(ct);
  if(usuario is null)return new(false,Array.Empty<Guid>());
  var cap=await Capacidade(uid,ct);if(!cap.Disponivel || cap.LimiteTotal is null)return new(false,Array.Empty<Guid>());
  var vidas=await (from p in Seguranca.Participacoes(uid) join v in db.Vidas.AsNoTracking() on p.VidaId equals v.VidaId where p.Papel==PapelParticipanteVidaEnum.Proprietario && v.StatusVida==StatusVidaEnum.Ativa orderby v.DataCriacao,v.VidaId select v).ToListAsync(ct);
  var limite=cap.LimiteTotal.Value;var escolhas=manter?.ToHashSet();if(escolhas!=null && (escolhas.Count!=manter!.Count || escolhas.Count>limite || escolhas.Any(id=>!vidas.Any(v=>v.VidaId==id))))throw new DadosInvalidosException("Seleção de vidas inválida.");
  var preservar=vidas.OrderByDescending(v=>escolhas?.Contains(v.VidaId)==true).Take(limite).Select(v=>v.VidaId).ToHashSet();var excedentes=vidas.Where(v=>!preservar.Contains(v.VidaId)).ToArray();
  if(db.ChangeTracker.Entries<Vida>().Any(e=>excedentes.Any(v=>v.VidaId==e.Entity.VidaId)))throw new InvalidOperationException("Contexto já rastreia a vida.");
  try{var agora=DateTime.UtcNow;foreach(var v in excedentes){db.Vidas.Attach(v);v.StatusVida=StatusVidaEnum.Inativa;v.DataInativacao=agora;v.DataAlteracao=agora;await RevogacaoTransferenciaVida.AplicarAsync(db,v.VidaId,null,uid,MotivoCancelamentoTransferenciaVidaEnum.VidaInativada,agora,ct);}await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return new(true,excedentes.Select(v=>v.VidaId).ToArray());}finally{foreach(var v in excedentes)db.Entry(v).State=EntityState.Detached;}
 }
}
