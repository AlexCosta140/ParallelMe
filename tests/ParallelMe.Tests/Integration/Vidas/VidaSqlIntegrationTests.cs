using Microsoft.EntityFrameworkCore;
using ParallelMe.Domain.Entities.Assinaturas;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ParallelMe.Domain.Entities.Vidas;
using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.DTOs.Vidas;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Vidas;
using ParallelMe.Infrastructure.Security;
namespace ParallelMe.Tests.Integration.Vidas;
[Collection("Perfil SQL exclusivo")]
public sealed class VidaSqlIntegrationTests
{
    private static ParallelMeDbContext Abrir(params IInterceptor[] interceptores) => new(new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL") ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;",o=>o.CommandTimeout(30)).AddInterceptors(interceptores).Options);
    private static async Task Executar(Func<ParallelMeDbContext,Guid,Guid,Task> teste)
    {
        await using var db=Abrir(); await db.Database.OpenConnectionAsync(); Assert.Equal("ParallelMe_Test",db.Database.GetDbConnection().Database); Assert.Equal("ParallelMe_Test",await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
        var ids=new List<Guid>();
        try
        {
            for(int i=0;i<2;i++) { var h=new PasswordHasher().GerarHash("PreferenciaTeste123!abc"); var email=$"pref-{Guid.NewGuid():N}@parallelme.local"; var u=Usuario.Criar("Nome","Teste",email,email.ToUpperInvariant(),new DateOnly(1990,1,1),"1.0",DateTime.UtcNow,"1.0",DateTime.UtcNow,h.PasswordHash,h.AlgoritmoHash,h.ParametrosHash); u.ConfirmarEmail(); ids.Add(u.UsuarioId); db.Usuarios.Add(u); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }
            var plano=await db.Planos.SingleAsync(x=>x.CodigoPlano=="A" && x.Ativo);
            var agora=DateTime.UtcNow;
            foreach(var uid in ids) db.Assinaturas.Add(new Assinatura {AssinaturaId=Guid.NewGuid(),UsuarioId=uid,PlanoId=plano.PlanoId,StatusAssinatura="ATIVA",DataContratacao=agora,DataCriacao=agora,DataInicioVigencia=agora.AddDays(-1),DataFimPeriodoAtual=agora.AddDays(30)});
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await teste(db,ids[0],ids[1]);
        }
        finally { db.ChangeTracker.Clear(); var vidas=await db.ParticipantesVida.Where(p=>ids.Contains(p.UsuarioId) && p.Papel==PapelParticipanteVidaEnum.Proprietario).Select(p=>p.VidaId).ToListAsync(); await db.ParticipantesVidaHistorico.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.ConvitesVida.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.ParticipantesVida.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.Vidas.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.CategoriasVida.Where(p=>p.UsuarioId.HasValue && ids.Contains(p.UsuarioId.Value)).ExecuteDeleteAsync(); await db.AssinaturasVidasAdicionais.Where(x=>db.Assinaturas.Any(a=>a.AssinaturaId==x.AssinaturaId && ids.Contains(a.UsuarioId))).ExecuteDeleteAsync(); await db.Assinaturas.Where(a=>ids.Contains(a.UsuarioId)).ExecuteDeleteAsync(); await db.Credenciais.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.Usuarios.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); }
    }
 private static VidaRepository Repo(ParallelMeDbContext db)=>new(db,new CalculadorCapacidadeVida(db),new ParallelMe.Application.Services.Admin.ParametroSistemaService(new ParallelMe.Infrastructure.Repositories.Admin.ParametroSistemaRepository(db)));
 private static async Task<Guid> Criar(VidaRepository r,Guid u,Guid? categoria=null){var a=await r.CriarAsync(u,new(){Nome="Teste",CategoriaVidaId=categoria});Assert.Equal(StatusCriacaoVida.Sucesso,a.Status);return a.Id!.Value;}
 [Fact] public Task CriacaoEPrivacidade()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var p=await db.ParticipantesVida.SingleAsync(x=>x.VidaId==id);Assert.Equal(u,p.UsuarioId);Assert.Equal(PapelParticipanteVidaEnum.Proprietario,p.Papel);Assert.Equal(StatusParticipacaoVidaEnum.Ativo,p.StatusParticipacao);
 var h=await db.ParticipantesVidaHistorico.SingleAsync(x=>x.VidaId==id);Assert.Equal(TipoEventoParticipanteVidaEnum.ProprietarioInicialCriado,h.TipoEvento);Assert.Equal(u,h.UsuarioAfetadoId);Assert.Equal(u,h.UsuarioResponsavelId);Assert.Equal(PapelParticipanteVidaEnum.Proprietario,h.PapelNovo);Assert.Null(h.PapelAnterior);Assert.Null(h.ConviteId);
 Assert.Null(await r.ObterAsync(outro,id));Assert.Equal(DateTimeKind.Utc,(await r.ObterAsync(u,id))!.DataCriacao.Kind);var l=(await r.ListarAsync(u,new()))!;Assert.Equal(1,l.Capacidade.VidasUtilizadas);Assert.Equal((int)await db.Planos.Where(x=>x.CodigoPlano=="A" && x.Ativo).Select(x=>x.QuantidadeVidasIncluidas).SingleAsync(),l.Capacidade.LimiteTotal);
 });
 [Fact] public Task Concorrencia()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);for(int i=0;i<limite-1;i++)await Criar(r,u);
 var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
 async Task<ResultadoCriacaoVida> Salvar(){await using var ctx=Abrir();await inicio.Task;return await Repo(ctx).CriarAsync(u,new(){Nome="Teste"});}
 var a=Salvar();var b=Salvar();inicio.SetResult();var resultados=await Task.WhenAll(a,b);Assert.Single(resultados,x=>x.Status==StatusCriacaoVida.Sucesso);Assert.Single(resultados,x=>x.Status==StatusCriacaoVida.LimiteAtingido);Assert.Equal(limite,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });
 [Theory][InlineData("PENDENTE")][InlineData("SUSPENSA")][InlineData("ENCERRADA")]
 public Task SemDireitoContratual(string status)=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.StatusAssinatura,status));var l=(await r.ListarAsync(u,new()))!;Assert.True(l.Capacidade.Disponivel);Assert.False(l.Capacidade.Provisoria);Assert.Equal(0,l.Capacidade.LimiteTotal);Assert.False(l.Capacidade.PodeCriarVida);Assert.Single(l.Vidas);Assert.NotNull(await r.ObterAsync(u,id));Assert.Equal(StatusCriacaoVida.LimiteAtingido,(await r.CriarAsync(u,new(){Nome="Teste"})).Status);});
 [Theory][InlineData(PapelParticipanteVidaEnum.Editor)][InlineData(PapelParticipanteVidaEnum.Leitor)]
 public Task Compartilhamento(PapelParticipanteVidaEnum papel)=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=papel,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();var l=(await r.ListarAsync(outro,new(SomenteCompartilhadas:true)))!;Assert.Single(l.Vidas);Assert.Equal(0,l.Capacidade.VidasUtilizadas);Assert.Empty((await r.ListarAsync(outro,new(SomenteProprias:true)))!.Vidas);await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,StatusVidaEnum.Inativa).SetProperty(x=>x.DataInativacao,(DateTime?)DateTime.UtcNow));Assert.Null(await r.ObterAsync(outro,id));Assert.NotNull(await r.ObterAsync(u,id));Assert.Empty((await r.ListarAsync(u,new()))!.Vidas);Assert.Single((await r.ListarAsync(u,new(IncluirInativas:true)))!.Vidas);await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,StatusVidaEnum.Ativa).SetProperty(x=>x.DataInativacao,(DateTime?)null));await db.ParticipantesVida.Where(x=>x.VidaId==id && x.UsuarioId==outro).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusParticipacao,StatusParticipacaoVidaEnum.Removido));Assert.Null(await r.ObterAsync(outro,id));});
 [Fact] public Task Categorias()=>Executar(async(db,u,outro)=>{var r=Repo(db);var c=new CategoriaVida{CategoriaVidaId=Guid.NewGuid(),UsuarioId=u,Nome="Teste "+Guid.NewGuid().ToString("N"),Ativa=true,DataCriacao=DateTime.UtcNow};db.CategoriasVida.Add(c);await db.SaveChangesAsync();db.ChangeTracker.Clear();Assert.Equal(StatusCriacaoVida.CategoriaIndisponivel,(await r.CriarAsync(outro,new(){Nome="Teste",CategoriaVidaId=c.CategoriaVidaId})).Status);var id=await Criar(r,u,c.CategoriaVidaId);await db.CategoriasVida.Where(x=>x.CategoriaVidaId==c.CategoriaVidaId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Ativa,false));Assert.False((await r.ObterAsync(u,id))!.Categoria!.Ativa);Assert.Equal(StatusCriacaoVida.CategoriaIndisponivel,(await r.CriarAsync(u,new(){Nome="Teste",CategoriaVidaId=c.CategoriaVidaId})).Status);Assert.Single((await r.ListarAsync(u,new(CategoriaVidaId:c.CategoriaVidaId)))!.Vidas);});

 private sealed class FalhaAposSalvar : SaveChangesInterceptor
 {
     public Guid VidaId { get; private set; }
     public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
     {
         var ctx = eventData.Context!;
         VidaId = ctx.ChangeTracker.Entries<Vida>().Single().Entity.VidaId;
         Assert.NotNull(ctx.Database.CurrentTransaction);
         Assert.True(result >= 3);
         throw new InvalidOperationException("Falha controlada apos persistencia");
     }
 }
 [Fact] public Task RollbackAposPersistencia()=>Executar(async(db,u,outro)=>{
     var falha=new FalhaAposSalvar();
     await using(var ctx=Abrir(falha)) {
         await ctx.Database.OpenConnectionAsync();
         Assert.Equal("ParallelMe_Test",await ctx.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
         var ex=await Assert.ThrowsAsync<InvalidOperationException>(()=>Repo(ctx).CriarAsync(u,new(){Nome="Rollback"}));
         Assert.Equal("Falha controlada apos persistencia",ex.Message);
     }
     Assert.NotEqual(Guid.Empty,falha.VidaId);
     try {
         Assert.False(await db.Vidas.AnyAsync(x=>x.VidaId==falha.VidaId));
         Assert.False(await db.ParticipantesVida.AnyAsync(x=>x.VidaId==falha.VidaId));
         Assert.False(await db.ParticipantesVidaHistorico.AnyAsync(x=>x.VidaId==falha.VidaId));
         Assert.Equal(0,(await Repo(db).ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
     } finally {
         await db.ParticipantesVidaHistorico.Where(x=>x.VidaId==falha.VidaId).ExecuteDeleteAsync();
         await db.ParticipantesVida.Where(x=>x.VidaId==falha.VidaId).ExecuteDeleteAsync();
         await db.Vidas.Where(x=>x.VidaId==falha.VidaId).ExecuteDeleteAsync();
     }
 });
 [Fact] public Task OrdenacaoEFiltrosComCategoriaGlobal()=>Executar(async(db,u,outro)=>{
     var r=Repo(db);
     var categoria=await db.CategoriasVida.Where(x=>x.EhSistema && x.Ativa && x.UsuarioId==null).OrderBy(x=>x.CategoriaVidaId).Select(x=>x.CategoriaVidaId).FirstAsync();
     var antiga=await Criar(r,u,categoria); var recente=await Criar(r,u);
     var compartilhada=await Criar(r,outro,categoria);
     db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=compartilhada,UsuarioId=u,Papel=PapelParticipanteVidaEnum.Editor,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});
     await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     var agora=DateTime.UtcNow;
     await db.Vidas.Where(x=>x.VidaId==antiga).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DataCriacao,agora.AddDays(-2)));
     await db.Vidas.Where(x=>x.VidaId==recente).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DataCriacao,agora.AddDays(-1)));
     await db.Vidas.Where(x=>x.VidaId==compartilhada).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DataCriacao,agora));
     Assert.Equal(new[]{compartilhada,recente,antiga},(await r.ListarAsync(u,new()))!.Vidas.Select(x=>x.VidaId).ToArray());
     Assert.Equal(antiga,Assert.Single((await r.ListarAsync(u,new(SomenteProprias:true,CategoriaVidaId:categoria)))!.Vidas).VidaId);
     Assert.Equal(compartilhada,Assert.Single((await r.ListarAsync(u,new(SomenteCompartilhadas:true,CategoriaVidaId:categoria)))!.Vidas).VidaId);
     Assert.Equal(categoria,(await r.ObterAsync(u,antiga))!.Categoria!.CategoriaVidaId);
 });
 [Theory][InlineData(StatusVidaEnum.ExclusaoSolicitada)][InlineData(StatusVidaEnum.Excluida)]
 public Task StatusOculto(StatusVidaEnum status)=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var id=await Criar(r,u);
     db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=PapelParticipanteVidaEnum.Editor,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});
     await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     var agora=DateTime.UtcNow;
     await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,status).SetProperty(x=>x.SolicitacaoExclusaoEm,(DateTime?)agora).SetProperty(x=>x.ExclusaoDefinitivaPrevistaEm,(DateTime?)agora.AddDays(30)).SetProperty(x=>x.ExclusaoSolicitadaPorUsuarioId,(Guid?)u));
     Assert.Null(await r.ObterAsync(u,id)); Assert.Null(await r.ObterAsync(outro,id));
     Assert.Empty((await r.ListarAsync(u,new(IncluirInativas:true)))!.Vidas);
     Assert.Empty((await r.ListarAsync(outro,new(IncluirInativas:true)))!.Vidas);
     Assert.Equal(0,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });
 [Fact] public Task CapacidadeDinamicaSemAlteracaoPermanente()=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var antes=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;
     var novo=(short)(antes==2?3:2);
     await using(var tx=await db.Database.BeginTransactionAsync()) {
         try {
             Assert.Equal(1,await db.Planos.Where(x=>x.CodigoPlano=="A" && x.Ativo).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.QuantidadeVidasIncluidas,novo)));
             var cap=(await r.ListarAsync(u,new()))!.Capacidade;
             Assert.Equal((int)novo,cap.LimiteTotal); Assert.Equal((int)novo,cap.VidasDisponiveis);
         } finally { await tx.RollbackAsync(); }
     }
     Assert.Equal(antes,(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal);
 });

 private static VidaEdicaoRequest Edicao(VidaResponse v)=>new(){Nome=v.Nome,Descricao=v.Descricao,CategoriaVidaId=v.Categoria?.CategoriaVidaId,Icone=v.Icone,Cor=v.Cor,VersaoRegistro=v.VersaoRegistro};
 [Fact] public Task EdicaoPersistenciaENoOp()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var antes=(await r.ObterAsync(u,id))!;Assert.Equal(8,antes.VersaoRegistro.Length);
 var igual=await r.EditarAsync(u,id,Edicao(antes));Assert.Equal(StatusEdicaoVida.Sucesso,igual.Status);Assert.Equal(antes.VersaoRegistro,igual.Vida!.VersaoRegistro);Assert.Equal(antes.DataAlteracao,igual.Vida.DataAlteracao);
 var novo=await Repo(db).EditarAsync(u,id,Edicao(antes) with {Nome="teste",Descricao="Nova",Icone="user",Cor="#ABCDEF"});Assert.Equal(StatusEdicaoVida.Sucesso,novo.Status);var v=novo.Vida!;Assert.Equal("teste",v.Nome);Assert.NotNull(v.DataAlteracao);Assert.False(antes.VersaoRegistro.SequenceEqual(v.VersaoRegistro));Assert.Equal(antes.DataCriacao,v.DataCriacao);Assert.Equal(antes.StatusVida,v.StatusVida);Assert.Equal(antes.ImagemCapaUrl,v.ImagemCapaUrl);
 Assert.Equal(StatusEdicaoVida.VersaoDesatualizada,(await r.EditarAsync(u,id,Edicao(v) with {VersaoRegistro=antes.VersaoRegistro})).Status);
 var limpo=await r.EditarAsync(u,id,Edicao(v) with {Descricao=null,Icone=null,Cor=null});Assert.Equal(StatusEdicaoVida.Sucesso,limpo.Status);var final=(await r.ObterAsync(u,id))!;Assert.Null(final.Descricao);Assert.Null(final.Icone);Assert.Null(final.Cor);Assert.Equal(limpo.Vida!.VersaoRegistro,final.VersaoRegistro);Assert.Equal(final.VersaoRegistro,Assert.Single((await r.ListarAsync(u,new()))!.Vidas).VersaoRegistro);Assert.Single(await db.ParticipantesVidaHistorico.Where(x=>x.VidaId==id).ToListAsync());
 });
 [Fact] public Task EdicaoConcorrente()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
 async Task<ResultadoEdicaoVida> Salvar(string nome){await using var ctx=Abrir();await inicio.Task;return await Repo(ctx).EditarAsync(u,id,Edicao(v) with {Nome=nome});}
 var a=Salvar("Vida A");var b=Salvar("Vida B");inicio.SetResult();var resultados=await Task.WhenAll(a,b);var vencedor=Assert.Single(resultados,x=>x.Status==StatusEdicaoVida.Sucesso);Assert.Single(resultados,x=>x.Status==StatusEdicaoVida.VersaoDesatualizada);var final=(await r.ObterAsync(u,id))!;Assert.Equal(vencedor.Vida!.Nome,final.Nome);Assert.Equal(vencedor.Vida.VersaoRegistro,final.VersaoRegistro);
 });
 [Theory][InlineData(PapelParticipanteVidaEnum.Editor)][InlineData(PapelParticipanteVidaEnum.Leitor)]
 public Task EdicaoPermissoes(PapelParticipanteVidaEnum papel)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;var p=Edicao(v) with {Nome="Bloqueado"};Assert.Equal(StatusEdicaoVida.NaoEncontrado,(await r.EditarAsync(outro,id,p)).Status);
 db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=papel,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();Assert.Equal(StatusEdicaoVida.NaoPermitida,(await r.EditarAsync(outro,id,p)).Status);
 await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,StatusVidaEnum.Inativa).SetProperty(x=>x.DataInativacao,(DateTime?)DateTime.UtcNow));Assert.Equal(StatusEdicaoVida.Inativa,(await r.EditarAsync(u,id,p)).Status);Assert.Equal(StatusEdicaoVida.NaoEncontrado,(await r.EditarAsync(outro,id,p)).Status);
 await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,StatusVidaEnum.Ativa).SetProperty(x=>x.DataInativacao,(DateTime?)null));await db.ParticipantesVida.Where(x=>x.VidaId==id && x.UsuarioId==outro).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusParticipacao,StatusParticipacaoVidaEnum.Removido));Assert.Equal(StatusEdicaoVida.NaoEncontrado,(await r.EditarAsync(outro,id,p)).Status);Assert.Equal(v.Nome,(await r.ObterAsync(u,id))!.Nome);
 });
 [Fact] public Task EdicaoCategorias()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);CategoriaVida Cat(Guid dono,bool ativa)=>new(){CategoriaVidaId=Guid.NewGuid(),UsuarioId=dono,Nome="Teste "+Guid.NewGuid().ToString("N"),Ativa=ativa,DataCriacao=DateTime.UtcNow};var c=Cat(u,true);var inativa=Cat(u,false);var alheia=Cat(outro,true);db.CategoriasVida.AddRange(c,inativa,alheia);await db.SaveChangesAsync();db.ChangeTracker.Clear();var id=await Criar(r,u,c.CategoriaVidaId);await db.CategoriasVida.Where(x=>x.CategoriaVidaId==c.CategoriaVidaId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Ativa,false));var v=(await r.ObterAsync(u,id))!;
 var ok=await r.EditarAsync(u,id,Edicao(v) with {Nome="Novo"});Assert.Equal(StatusEdicaoVida.Sucesso,ok.Status);Assert.False(ok.Vida!.Categoria!.Ativa);foreach(var cat in new[]{inativa.CategoriaVidaId,alheia.CategoriaVidaId,Guid.NewGuid()})Assert.Equal(StatusEdicaoVida.CategoriaIndisponivel,(await r.EditarAsync(u,id,Edicao(ok.Vida) with {CategoriaVidaId=cat})).Status);
 var limpo=await r.EditarAsync(u,id,Edicao(ok.Vida) with {CategoriaVidaId=null});Assert.Equal(StatusEdicaoVida.Sucesso,limpo.Status);Assert.Null((await r.ObterAsync(u,id))!.Categoria);
 });
 private sealed class FalhaEdicao : SaveChangesInterceptor {
 public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,int result,CancellationToken cancellationToken=default){Assert.NotNull(eventData.Context!.Database.CurrentTransaction);Assert.Equal(1,result);throw new InvalidOperationException("Falha controlada na edicao");}
 }
 [Fact] public Task EdicaoRollback()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;await using(var ctx=Abrir(new FalhaEdicao())){await ctx.Database.OpenConnectionAsync();Assert.Equal("ParallelMe_Test",await ctx.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());var ex=await Assert.ThrowsAsync<InvalidOperationException>(()=>Repo(ctx).EditarAsync(u,id,Edicao(v) with {Nome="Rollback"}));Assert.Equal("Falha controlada na edicao",ex.Message);}var final=(await r.ObterAsync(u,id))!;Assert.Equal(v.Nome,final.Nome);Assert.Equal(v.DataAlteracao,final.DataAlteracao);Assert.Equal(v.VersaoRegistro,final.VersaoRegistro);
 });
 [Theory][InlineData(StatusVidaEnum.ExclusaoSolicitada)][InlineData(StatusVidaEnum.Excluida)]
 public Task EdicaoStatusOculto(StatusVidaEnum status)=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,status).SetProperty(x=>x.SolicitacaoExclusaoEm,(DateTime?)DateTime.UtcNow).SetProperty(x=>x.ExclusaoDefinitivaPrevistaEm,(DateTime?)DateTime.UtcNow.AddDays(30)).SetProperty(x=>x.ExclusaoSolicitadaPorUsuarioId,(Guid?)u));Assert.Equal(StatusEdicaoVida.NaoEncontrado,(await r.EditarAsync(u,id,Edicao(v))).Status);});


 [Fact] public Task EdicaoParticipanteSaiu()=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var id=await Criar(r,u); var v=(await r.ObterAsync(u,id))!;
     db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=PapelParticipanteVidaEnum.Editor,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});
     await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     Assert.Equal(StatusEdicaoVida.NaoPermitida,(await r.EditarAsync(outro,id,Edicao(v))).Status);
     await db.ParticipantesVida.Where(x=>x.VidaId==id && x.UsuarioId==outro).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusParticipacao,StatusParticipacaoVidaEnum.SaiuDaVida).SetProperty(x=>x.DataSaida,(DateTime?)DateTime.UtcNow));
     Assert.Equal(StatusEdicaoVida.NaoEncontrado,(await r.EditarAsync(outro,id,Edicao(v) with {Nome="Bloqueado"})).Status);
     var final=(await r.ObterAsync(u,id))!; Assert.Equal(v.Nome,final.Nome); Assert.Equal(v.VersaoRegistro,final.VersaoRegistro);
 });
 [Fact] public Task EdicaoNovaCategoriaGlobal()=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var id=await Criar(r,u); var v=(await r.ObterAsync(u,id))!;
     var cat=await db.CategoriasVida.Where(x=>x.EhSistema && x.Ativa && x.UsuarioId==null).OrderBy(x=>x.CategoriaVidaId).Select(x=>x.CategoriaVidaId).FirstAsync();
     var resultado=await r.EditarAsync(u,id,Edicao(v) with {CategoriaVidaId=cat}); Assert.Equal(StatusEdicaoVida.Sucesso,resultado.Status);
     Assert.Equal(cat,resultado.Vida!.Categoria!.CategoriaVidaId); Assert.True(resultado.Vida.Categoria.Ativa);
     var final=(await r.ObterAsync(u,id))!; Assert.Equal(cat,final.Categoria!.CategoriaVidaId); Assert.False(v.VersaoRegistro.SequenceEqual(final.VersaoRegistro));
 });
 [Fact] public Task EdicaoSubstituiCategoriaPersonalizada()=>Executar(async(db,u,outro)=>{
     CategoriaVida Cat()=>new(){CategoriaVidaId=Guid.NewGuid(),UsuarioId=u,Nome="Teste "+Guid.NewGuid().ToString("N"),Ativa=true,DataCriacao=DateTime.UtcNow};
     var a=Cat(); var b=Cat(); db.CategoriasVida.AddRange(a,b); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     var r=Repo(db); var id=await Criar(r,u,a.CategoriaVidaId); var v=(await r.ObterAsync(u,id))!;
     var resultado=await r.EditarAsync(u,id,Edicao(v) with {CategoriaVidaId=b.CategoriaVidaId}); Assert.Equal(StatusEdicaoVida.Sucesso,resultado.Status);
     Assert.Equal(b.CategoriaVidaId,resultado.Vida!.Categoria!.CategoriaVidaId); Assert.Equal(b.CategoriaVidaId,(await r.ObterAsync(u,id))!.Categoria!.CategoriaVidaId);
     Assert.False(v.VersaoRegistro.SequenceEqual(resultado.Vida.VersaoRegistro)); Assert.True(await db.CategoriasVida.AnyAsync(x=>x.CategoriaVidaId==a.CategoriaVidaId && x.Ativa));
 });
 [Fact] public Task EdicaoSomenteCapitalizacao()=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var id=await Criar(r,u); var v=(await r.ObterAsync(u,id))!; Assert.Equal("Teste",v.Nome);
     var resultado=await r.EditarAsync(u,id,Edicao(v) with {Nome="teste"}); Assert.Equal(StatusEdicaoVida.Sucesso,resultado.Status);
     var final=(await r.ObterAsync(u,id))!; Assert.Equal("teste",final.Nome); Assert.NotNull(final.DataAlteracao); Assert.False(v.VersaoRegistro.SequenceEqual(final.VersaoRegistro)); Assert.Equal(resultado.Vida!.VersaoRegistro,final.VersaoRegistro);
 });
 [Fact] public Task EdicaoComTodasVagasOcupadas()=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value; Assert.InRange(limite,2,100);
     var id=await Criar(r,u); for(int i=1;i<limite;i++) await Criar(r,u);
     var cap=(await r.ListarAsync(u,new()))!.Capacidade; Assert.Equal(limite,cap.VidasUtilizadas); Assert.Equal(0,cap.VidasDisponiveis); Assert.False(cap.PodeCriarVida);
     Assert.Equal(StatusCriacaoVida.LimiteAtingido,(await r.CriarAsync(u,new(){Nome="Excedente"})).Status);
     var v=(await r.ObterAsync(u,id))!; var resultado=await r.EditarAsync(u,id,Edicao(v) with {Nome="Editada"}); Assert.Equal(StatusEdicaoVida.Sucesso,resultado.Status);
     Assert.Equal("Editada",(await r.ObterAsync(u,id))!.Nome); Assert.Equal(limite,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });
 [Fact] public Task EdicaoSucessivaComNovaVersao()=>Executar(async(db,u,outro)=>{
     var r=Repo(db); var id=await Criar(r,u); var v1=(await r.ObterAsync(u,id))!;
     var a=await r.EditarAsync(u,id,Edicao(v1) with {Nome="Primeira"}); Assert.Equal(StatusEdicaoVida.Sucesso,a.Status); var v2=a.Vida!;
     var b=await r.EditarAsync(u,id,Edicao(v2) with {Nome="Segunda"}); Assert.Equal(StatusEdicaoVida.Sucesso,b.Status); var v3=b.Vida!;
     Assert.False(v1.VersaoRegistro.SequenceEqual(v2.VersaoRegistro)); Assert.False(v2.VersaoRegistro.SequenceEqual(v3.VersaoRegistro));
     Assert.Equal(StatusEdicaoVida.VersaoDesatualizada,(await r.EditarAsync(u,id,Edicao(v2))).Status);
     var final=(await r.ObterAsync(u,id))!; Assert.Equal("Segunda",final.Nome); Assert.Equal(v3.VersaoRegistro,final.VersaoRegistro); Assert.Equal(v3.DataAlteracao,final.DataAlteracao);
 });

 [Theory][InlineData(false)][InlineData(true)]
 public Task ExclusaoRecuperacao(bool inativa)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);
 if(inativa) await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(x=>x.SetProperty(v=>v.StatusVida,StatusVidaEnum.Inativa).SetProperty(v=>v.DataInativacao,DateTime.UtcNow));
 var v=(await r.ObterAsync(u,id))!;var pedido=new VidaExclusaoRequest{NomeConfirmacao=v.Nome,VersaoRegistro=v.VersaoRegistro};
 Assert.Equal(StatusExclusaoVida.NomeInvalido,(await r.SolicitarExclusaoAsync(u,id,pedido with {NomeConfirmacao="teste"})).Status);
 Assert.Equal(StatusExclusaoVida.NaoEncontrado,(await r.SolicitarExclusaoAsync(outro,id,pedido)).Status);
 var e=await r.SolicitarExclusaoAsync(u,id,pedido);Assert.Equal(StatusExclusaoVida.Sucesso,e.Status);var l=e.Vida!;
 Assert.True(l.ExclusaoDefinitivaPrevistaEm>l.SolicitacaoExclusaoEm);Assert.False(l.PrazoExpirado);Assert.False(v.VersaoRegistro.SequenceEqual(l.VersaoRegistro));
 Assert.Null(await r.ObterAsync(u,id));Assert.Null(await r.ObterLixeiraAsync(outro,id));Assert.Empty((await r.ListarLixeiraAsync(outro))!.Vidas);Assert.Single((await r.ListarLixeiraAsync(u))!.Vidas);Assert.Equal(0,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 Assert.Equal(StatusExclusaoVida.JaSolicitada,(await r.SolicitarExclusaoAsync(u,id,pedido)).Status);Assert.Equal(l.ExclusaoDefinitivaPrevistaEm,(await r.ObterLixeiraAsync(u,id))!.ExclusaoDefinitivaPrevistaEm);
 Assert.Equal(StatusRecuperacaoVida.VersaoDesatualizada,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);
 Assert.Equal(StatusRecuperacaoVida.NaoEncontrado,(await r.RecuperarAsync(outro,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);
 await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.DataInicioVigencia,(DateTime?)null));
 Assert.Equal(StatusRecuperacaoVida.CapacidadeIndisponivel,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);
 await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.DataInicioVigencia,(DateTime?)DateTime.UtcNow.AddDays(-1)));
 var rec=await r.RecuperarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro});Assert.Equal(StatusRecuperacaoVida.Sucesso,rec.Status);Assert.Equal((byte)1,rec.Vida!.StatusVida);Assert.Null(await r.ObterLixeiraAsync(u,id));
 var salvo=await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id);Assert.Null(salvo.SolicitacaoExclusaoEm);Assert.Null(salvo.ExclusaoDefinitivaPrevistaEm);Assert.Null(salvo.ExclusaoSolicitadaPorUsuarioId);Assert.Null(salvo.DataInativacao);
 });
 [Fact] public Task RecuperacaoExpirada()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;Assert.Equal(StatusExclusaoVida.Sucesso,(await r.SolicitarExclusaoAsync(u,id,new(){NomeConfirmacao=v.Nome,VersaoRegistro=v.VersaoRegistro})).Status);
 var agora=DateTime.UtcNow;await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(x=>x.SetProperty(v=>v.SolicitacaoExclusaoEm,agora.AddDays(-2)).SetProperty(v=>v.ExclusaoDefinitivaPrevistaEm,agora.AddDays(-1)));
 var l=(await r.ObterLixeiraAsync(u,id))!;Assert.True(l.PrazoExpirado);Assert.Equal(StatusRecuperacaoVida.PrazoExpirado,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);
 });
 [Fact] public Task RecuperacaoSemVaga()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;var e=await r.SolicitarExclusaoAsync(u,id,new(){NomeConfirmacao=v.Nome,VersaoRegistro=v.VersaoRegistro});Assert.Equal(StatusExclusaoVida.Sucesso,e.Status);
 var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);for(int i=0;i<limite;i++)await Criar(r,u);
 Assert.Equal(StatusRecuperacaoVida.LimiteAtingido,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=e.Vida!.VersaoRegistro})).Status);Assert.NotNull(await r.ObterLixeiraAsync(u,id));
 });

 private static VidaExclusaoRequest PedidoExclusao(VidaResponse v)=>new(){NomeConfirmacao=v.Nome,VersaoRegistro=v.VersaoRegistro};
 private static async Task<VidaLixeiraResponse> ExcluirTeste(VidaRepository r,Guid u,Guid id){var e=await r.SolicitarExclusaoAsync(u,id,PedidoExclusao((await r.ObterAsync(u,id))!));Assert.Equal(StatusExclusaoVida.Sucesso,e.Status);return e.Vida!;}
 private static ConviteVida ConviteTeste(Guid id,Guid u,StatusConviteVidaEnum status){var agora=DateTime.UtcNow;var email=$"convite-{Guid.NewGuid():N}@parallelme.local";return new(){ConviteId=Guid.NewGuid(),VidaId=id,ConvidadoPorUsuarioId=u,EmailDestino=email,EmailDestinoNormalizado=email.ToUpperInvariant(),PapelConvidado=PapelParticipanteVidaEnum.Editor,TokenHash=System.Security.Cryptography.RandomNumberGenerator.GetBytes(64),StatusConvite=status,DataCriacao=agora.AddDays(-2),DataExpiracao=agora.AddDays(-1),DataResposta=status==StatusConviteVidaEnum.Aceito||status==StatusConviteVidaEnum.Recusado?agora.AddDays(-1):null,DataRevogacao=status==StatusConviteVidaEnum.Revogado?agora.AddDays(-1):null};}
 [Theory][InlineData(PapelParticipanteVidaEnum.Editor,StatusParticipacaoVidaEnum.Ativo)][InlineData(PapelParticipanteVidaEnum.Leitor,StatusParticipacaoVidaEnum.Ativo)][InlineData(PapelParticipanteVidaEnum.Editor,StatusParticipacaoVidaEnum.Removido)][InlineData(PapelParticipanteVidaEnum.Leitor,StatusParticipacaoVidaEnum.SaiuDaVida)]
 public Task ExclusaoParticipantes(PapelParticipanteVidaEnum papel,StatusParticipacaoVidaEnum status)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;
 db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=papel,StatusParticipacao=status,DataEntrada=DateTime.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();
 Assert.Equal(status==StatusParticipacaoVidaEnum.Ativo?StatusExclusaoVida.NaoPermitida:StatusExclusaoVida.NaoEncontrado,(await r.SolicitarExclusaoAsync(outro,id,PedidoExclusao(v))).Status);
 var l=await ExcluirTeste(r,u,id);Assert.Null(await r.ObterAsync(outro,id));Assert.Null(await r.ObterLixeiraAsync(outro,id));Assert.Equal(StatusRecuperacaoVida.NaoEncontrado,(await r.RecuperarAsync(outro,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);
 Assert.Equal(StatusRecuperacaoVida.Sucesso,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);var p=await db.ParticipantesVida.AsNoTracking().SingleAsync(x=>x.VidaId==id&&x.UsuarioId==outro);Assert.Equal(papel,p.Papel);Assert.Equal(status,p.StatusParticipacao);Assert.Equal(status==StatusParticipacaoVidaEnum.Ativo,(await r.ObterAsync(outro,id))!=null);
 });
 [Fact] public Task ExclusaoConvitesHistorico()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var convites=Enum.GetValues<StatusConviteVidaEnum>().Select(x=>ConviteTeste(id,u,x)).ToList();var vigente=ConviteTeste(id,u,StatusConviteVidaEnum.Pendente);vigente.DataExpiracao=DateTime.UtcNow.AddDays(2);convites.Add(vigente);db.ConvitesVida.AddRange(convites);await db.SaveChangesAsync();db.ChangeTracker.Clear();
 var l=await ExcluirTeste(r,u,id);var salvos=await db.ConvitesVida.AsNoTracking().Where(x=>x.VidaId==id).ToListAsync();var historicos=await db.ParticipantesVidaHistorico.AsNoTracking().Where(x=>x.VidaId==id&&x.TipoEvento==TipoEventoParticipanteVidaEnum.ConviteRevogado).ToListAsync();Assert.Equal(2,historicos.Count);
 foreach(var c in convites){var salvo=salvos.Single(x=>x.ConviteId==c.ConviteId);Assert.Equal(c.StatusConvite==StatusConviteVidaEnum.Pendente?StatusConviteVidaEnum.Revogado:c.StatusConvite,salvo.StatusConvite);if(c.StatusConvite==StatusConviteVidaEnum.Pendente){Assert.Equal(l.SolicitacaoExclusaoEm,salvo.DataRevogacao);var h=Assert.Single(historicos,x=>x.ConviteId==c.ConviteId);Assert.Equal(u,h.UsuarioResponsavelId);Assert.Equal(c.EmailDestino,h.EmailAfetado);}else {Assert.Equal(c.DataRevogacao.HasValue,salvo.DataRevogacao.HasValue);if(c.DataRevogacao.HasValue)Assert.InRange(Math.Abs((c.DataRevogacao.Value-salvo.DataRevogacao!.Value).TotalMilliseconds),0,1);}}
 Assert.Equal(StatusRecuperacaoVida.Sucesso,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);Assert.Equal(3,await db.ConvitesVida.CountAsync(x=>x.VidaId==id&&x.StatusConvite==StatusConviteVidaEnum.Revogado));
 });
 [Fact] public Task ExclusaoConcorrente()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var p=PedidoExclusao((await r.ObterAsync(u,id))!);var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
 async Task<ResultadoExclusaoVida> Salvar(){await using var ctx=Abrir();await inicio.Task;return await Repo(ctx).SolicitarExclusaoAsync(u,id,p);}
 var a=Salvar();var b=Salvar();inicio.SetResult();var resultados=await Task.WhenAll(a,b);var ok=Assert.Single(resultados,x=>x.Status==StatusExclusaoVida.Sucesso);Assert.Single(resultados,x=>x.Status==StatusExclusaoVida.JaSolicitada);Assert.Equal(ok.Vida!.VersaoRegistro,(await r.ObterLixeiraAsync(u,id))!.VersaoRegistro);
 });
 [Theory][InlineData(false)][InlineData(true)] public Task RecuperacaoConcorrente(bool criar)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var a=await Criar(r,u);var b=await Criar(r,u);var la=await ExcluirTeste(r,u,a);var lb=await ExcluirTeste(r,u,b);var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);for(int i=0;i<limite-1;i++)await Criar(r,u);
 var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
 async Task<bool> Recuperar(Guid id,VidaLixeiraResponse l){await using var ctx=Abrir();await inicio.Task;var res=await Repo(ctx).RecuperarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro});Assert.Contains(res.Status,new[]{StatusRecuperacaoVida.Sucesso,StatusRecuperacaoVida.LimiteAtingido});return res.Status==StatusRecuperacaoVida.Sucesso;}
 async Task<bool> Criacao(){await using var ctx=Abrir();await inicio.Task;var res=await Repo(ctx).CriarAsync(u,new(){Nome="Concorrente"});Assert.Contains(res.Status,new[]{StatusCriacaoVida.Sucesso,StatusCriacaoVida.LimiteAtingido});return res.Status==StatusCriacaoVida.Sucesso;}
 var t1=Recuperar(a,la);var t2=criar?Criacao():Recuperar(b,lb);inicio.SetResult();Assert.Single(await Task.WhenAll(t1,t2),x=>x);Assert.Equal(limite,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });
 private sealed class FalhaLixeira : SaveChangesInterceptor {public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,int result,CancellationToken cancellationToken=default){Assert.NotNull(eventData.Context!.Database.CurrentTransaction);throw new InvalidOperationException("Falha controlada lixeira");}}
 [Theory][InlineData(false)][InlineData(true)] public Task LixeiraRollback(bool recuperar)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var c=ConviteTeste(id,u,StatusConviteVidaEnum.Pendente);db.ConvitesVida.Add(c);await db.SaveChangesAsync();db.ChangeTracker.Clear();var v=(await r.ObterAsync(u,id))!;var l=recuperar?await ExcluirTeste(r,u,id):null;
 await using(var ctx=Abrir(new FalhaLixeira())){await ctx.Database.OpenConnectionAsync();Assert.Equal("ParallelMe_Test",await ctx.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());var ex=await Assert.ThrowsAsync<InvalidOperationException>(async()=>{if(recuperar)await Repo(ctx).RecuperarAsync(u,id,new(){VersaoRegistro=l!.VersaoRegistro});else await Repo(ctx).SolicitarExclusaoAsync(u,id,PedidoExclusao(v));});Assert.Equal("Falha controlada lixeira",ex.Message);}
 var salvo=await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id);Assert.Equal(recuperar?StatusVidaEnum.ExclusaoSolicitada:StatusVidaEnum.Ativa,salvo.StatusVida);Assert.Equal(recuperar?l!.VersaoRegistro:v.VersaoRegistro,salvo.VersaoRegistro);Assert.Equal(recuperar?StatusConviteVidaEnum.Revogado:StatusConviteVidaEnum.Pendente,(await db.ConvitesVida.AsNoTracking().SingleAsync(x=>x.ConviteId==c.ConviteId)).StatusConvite);Assert.Equal(recuperar?1:0,await db.ParticipantesVidaHistorico.CountAsync(x=>x.VidaId==id&&x.TipoEvento==TipoEventoParticipanteVidaEnum.ConviteRevogado));
 });
 private sealed class PrazoTeste : IParametroSistemaService {
 public int Dias=30;public bool Falhar;
 public Task<ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves,CancellationToken cancellationToken=default){if(Falhar)throw new ParametroSistemaIndisponivelException("Falha controlada");return Task.FromResult(new ParametrosSistema(chaves.Select(c=>new ParametroSistemaLeitura(c,"INTEIRO",Dias.ToString(System.Globalization.CultureInfo.InvariantCulture),true))));}}
 [Fact] public Task PrazoPreservado()=>Executar(async(db,u,outro)=>{
 var p=new PrazoTeste();var r=new VidaRepository(db,new CalculadorCapacidadeVida(db),p);var a=await Criar(r,u);var la=await ExcluirTeste(r,u,a);p.Dias=5;var b=await Criar(r,u);var lb=await ExcluirTeste(r,u,b);Assert.Equal(TimeSpan.FromDays(30),la.ExclusaoDefinitivaPrevistaEm-la.SolicitacaoExclusaoEm);Assert.Equal(TimeSpan.FromDays(5),lb.ExclusaoDefinitivaPrevistaEm-lb.SolicitacaoExclusaoEm);Assert.Equal(la.ExclusaoDefinitivaPrevistaEm,(await r.ObterLixeiraAsync(u,a))!.ExclusaoDefinitivaPrevistaEm);
 });
 [Theory][InlineData(0,false)][InlineData(-1,false)][InlineData(int.MaxValue,false)][InlineData(30,true)] public Task PrazoInvalido(int dias,bool falhar)=>Executar(async(db,u,outro)=>{
 var r=new VidaRepository(db,new CalculadorCapacidadeVida(db),new PrazoTeste{Dias=dias,Falhar=falhar});var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(()=>r.SolicitarExclusaoAsync(u,id,PedidoExclusao(v)));Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);Assert.Null(await r.ObterLixeiraAsync(u,id));
 });

 // Capacidade contratual: apenas registros temporarios da fixture exclusiva.
 [Theory]
 [InlineData("A")][InlineData("B")][InlineData("C")]
 public Task CapacidadePlanoContratado(string codigo)=>Executar(async(db,u,outro)=>{
     var plano=await db.Planos.AsNoTracking().SingleAsync(x=>x.CodigoPlano==codigo);
     await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.PlanoId,plano.PlanoId));
     var c=await new CalculadorCapacidadeVida(db).CalcularAsync(u);
     Assert.True(c.Disponivel); Assert.False(c.Provisoria); Assert.Equal((int)plano.QuantidadeVidasIncluidas,c.VidasIncluidas); Assert.Equal(0,c.VidasAdicionais); Assert.Equal(c.VidasIncluidas,c.LimiteTotal); Assert.Equal(c.LimiteTotal,c.VidasDisponiveis); Assert.Equal(0,c.VidasUtilizadas); Assert.True(c.PodeCriarVida);
 });
 [Fact] public Task CapacidadeSemAssinatura()=>Executar(async(db,u,outro)=>{
     await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteDeleteAsync();
     var c=await new CalculadorCapacidadeVida(db).CalcularAsync(u); Assert.True(c.Disponivel); Assert.Equal(0,c.LimiteTotal); Assert.False(c.PodeCriarVida);
 });
 [Theory]
 [InlineData("ATIVA",-2,2,0,0,true,true)]
 [InlineData("ATIVA",1,2,0,0,true,false)]
 [InlineData("ATIVA",-2,-1,0,0,true,false)]
 [InlineData("ATIVA",-2,2,-1,0,true,false)]
 [InlineData("ATIVA",-2,2,1,0,true,true)]
 [InlineData("ATIVA",-2,2,0,1,false,false)]
 [InlineData("ATIVA",-2,2,0,2,false,false)]
 [InlineData("CANCELADA",-2,-1,0,0,true,false)]
 [InlineData("EM_ATRASO",-2,-1,0,0,true,true)]
 [InlineData("EM_ATRASO",-2,-1,0,3,false,false)]
 [InlineData("EM_ATRASO",-2,-1,0,4,true,false)]
 [InlineData("EM_ATRASO",-2,-1,-1,0,true,false)]
 [InlineData("EM_ATRASO",1,2,0,0,true,false)]
 [InlineData("EM_ATRASO",-2,-1,0,1,false,false)]
 [InlineData("EM_ATRASO",-2,-1,0,2,false,false)]
 public Task CapacidadeVigenciaContratual(string status,int inicio,int fim,int cancelamento,int variante,bool disponivel,bool direito)=>Executar(async(db,u,outro)=>{
     var agora=DateTime.UtcNow;
     DateTime? di=variante==1?null:agora.AddDays(inicio);
     DateTime? df=variante==2?null:agora.AddDays(fim);
     DateTime? dc=cancelamento==0?null:agora.AddDays(cancelamento);
     DateTime? tolerancia=variante==3?null:agora.AddDays(variante==4?-1:1);
     await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.StatusAssinatura,status).SetProperty(a=>a.DataInicioVigencia,di).SetProperty(a=>a.DataFimPeriodoAtual,df).SetProperty(a=>a.DataCancelamentoEfetivo,dc).SetProperty(a=>a.DataFimToleranciaPagamento,tolerancia));
     var c=await new CalculadorCapacidadeVida(db).CalcularAsync(u);
     Assert.Equal(disponivel,c.Disponivel); Assert.False(c.Provisoria); Assert.Equal(direito,c.PodeCriarVida);
     if(!disponivel){Assert.Null(c.LimiteTotal);Assert.Null(c.VidasDisponiveis);}
     else if(!direito){Assert.Equal(0,c.LimiteTotal);Assert.Equal(0,c.VidasDisponiveis);}
     else {Assert.True(c.LimiteTotal>=2);Assert.Equal(c.LimiteTotal,c.VidasDisponiveis);}
 });
 [Theory]
 [InlineData("ATIVA",-2,2,0,1)]
 [InlineData("CANCELAMENTO_AGENDADO",-2,2,1,1)]
 [InlineData("PENDENTE",-2,2,0,0)]
 [InlineData("SUSPENSA",-2,2,0,0)]
 [InlineData("CANCELADA",-2,2,0,0)]
 [InlineData("ATIVA",1,2,0,0)]
 [InlineData("ATIVA",-2,-1,0,0)]
 [InlineData("ATIVA",-2,2,-1,0)]
 [InlineData("ATIVA",0,2,0,-1)]
 [InlineData("ATIVA",-2,0,0,1)]
 public Task CapacidadeAdicionalVigencia(string status,int inicio,int fim,int cancelamento,int esperado)=>Executar(async(db,u,outro)=>{
     var a=await db.Assinaturas.AsNoTracking().SingleAsync(x=>x.UsuarioId==u);var agora=DateTime.UtcNow;
     db.AssinaturasVidasAdicionais.Add(new AssinaturaVidaAdicional{AssinaturaVidaAdicionalId=Guid.NewGuid(),AssinaturaId=a.AssinaturaId,StatusAdicional=status,ValorMensal=10,DataCriacao=agora,DataInicioVigencia=inicio==0?null:agora.AddDays(inicio),DataFimVigencia=fim==0?null:agora.AddDays(fim),DataCancelamentoEfetivo=cancelamento==0?null:agora.AddDays(cancelamento),CancelamentoAgendado=status=="CANCELAMENTO_AGENDADO"});
     await db.SaveChangesAsync();db.ChangeTracker.Clear();
     var c=await new CalculadorCapacidadeVida(db).CalcularAsync(u);if(esperado<0) ConferirCapacidadeInconsistente(c,0);
     else {Assert.True(c.Disponivel);Assert.Equal(esperado,c.VidasAdicionais);Assert.Equal(c.VidasIncluidas+esperado,c.LimiteTotal);}
     Assert.Equal(0,(await new CalculadorCapacidadeVida(db).CalcularAsync(outro)).VidasAdicionais);
 });

 // Relogio fixo com precisao compativel com datetime2(3).
 private sealed class RelogioCapacidade(DateTime instante) : TimeProvider
 {
     public override DateTimeOffset GetUtcNow() => new DateTimeOffset(instante);
 }
 private static DateTime InstanteCapacidade() => new(2030, 1, 15, 12, 0, 0, DateTimeKind.Utc);
 [Theory]
 [InlineData(0)][InlineData(1)][InlineData(2)]
 public Task CapacidadeConfiguracaoPlano(int caso)=>Executar(async(db,u,outro)=>{
     var plano=await db.Planos.AsNoTracking().SingleAsync(x=>x.CodigoPlano=="A");
     await using var tx=await db.Database.BeginTransactionAsync();
     try {
         var query=db.Planos.Where(x=>x.PlanoId==plano.PlanoId);
         if(caso==0) await query.ExecuteUpdateAsync(x=>x.SetProperty(a=>a.QuantidadeVidasIncluidas,(short)5));
         if(caso==1) await query.ExecuteUpdateAsync(x=>x.SetProperty(a=>a.DisponivelParaVenda,false));
         if(caso==2) await query.ExecuteUpdateAsync(x=>x.SetProperty(a=>a.Ativo,false).SetProperty(a=>a.DisponivelParaVenda,false));
         var cap=await new CalculadorCapacidadeVida(db).CalcularAsync(u);
         Assert.True(cap.Disponivel); Assert.False(cap.Provisoria); Assert.Equal(caso==0?5:(int)plano.QuantidadeVidasIncluidas,cap.LimiteTotal); Assert.True(cap.PodeCriarVida);
     } finally { await tx.RollbackAsync(); }
 });
 [Theory]
 [InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)]
 public Task CapacidadeFronteiraContrato(int caso)=>Executar(async(db,u,outro)=>{
     var t=InstanteCapacidade(); var calc=new CalculadorCapacidadeVida(db,new RelogioCapacidade(t));
     foreach(var delta in new[]{-1,0,1}) {
         var limite=t.AddMilliseconds(delta);
         DateTime? inicio=caso==0?limite:t.AddDays(-2);
         DateTime? fim=caso==1?limite:caso==3?t.AddDays(-1):t.AddDays(2);
         DateTime? cancelamento=caso==2?limite:null;
         DateTime? tolerancia=caso==3?limite:null;
         await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.StatusAssinatura,caso==3?"EM_ATRASO":"ATIVA").SetProperty(a=>a.DataInicioVigencia,inicio).SetProperty(a=>a.DataFimPeriodoAtual,fim).SetProperty(a=>a.DataCancelamentoEfetivo,cancelamento).SetProperty(a=>a.DataFimToleranciaPagamento,tolerancia));
         var cap=await calc.CalcularAsync(u); var direito=caso==0?delta<=0:delta>0;
         Assert.True(cap.Disponivel); Assert.Equal(direito,cap.PodeCriarVida); Assert.Equal(direito,cap.LimiteTotal>=2);
         if(!direito) Assert.Equal(0,cap.LimiteTotal);
     }
 });
 [Fact] public Task CapacidadeMultiplosAdicionais()=>Executar(async(db,u,outro)=>{
     var a=await db.Assinaturas.AsNoTracking().SingleAsync(x=>x.UsuarioId==u); var t=DateTime.UtcNow;
     foreach(var status in new[]{"ATIVA","ATIVA","CANCELAMENTO_AGENDADO","PENDENTE"})
         db.AssinaturasVidasAdicionais.Add(new AssinaturaVidaAdicional{AssinaturaVidaAdicionalId=Guid.NewGuid(),AssinaturaId=a.AssinaturaId,StatusAdicional=status,ValorMensal=10,DataCriacao=t,DataInicioVigencia=t.AddDays(-1),DataFimVigencia=t.AddDays(1),CancelamentoAgendado=status=="CANCELAMENTO_AGENDADO"});
     await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     var calc=new CalculadorCapacidadeVida(db); var cap=await calc.CalcularAsync(u);
     Assert.True(cap.Disponivel); Assert.Equal(3,cap.VidasAdicionais); Assert.Equal(cap.VidasIncluidas+3,cap.LimiteTotal); Assert.Equal(0,(await calc.CalcularAsync(outro)).VidasAdicionais);
 });
 [Fact] public Task CapacidadeFronteirasAdicional()=>Executar(async(db,u,outro)=>{
     var t=InstanteCapacidade(); var a=await db.Assinaturas.AsNoTracking().SingleAsync(x=>x.UsuarioId==u);
     await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.DataInicioVigencia,(DateTime?)t.AddDays(-2)).SetProperty(y=>y.DataFimPeriodoAtual,(DateTime?)t.AddDays(2)));
     var id=Guid.NewGuid(); db.AssinaturasVidasAdicionais.Add(new AssinaturaVidaAdicional{AssinaturaVidaAdicionalId=id,AssinaturaId=a.AssinaturaId,StatusAdicional="ATIVA",ValorMensal=10,DataCriacao=t.AddDays(-2),DataInicioVigencia=t.AddDays(-1)});
     await db.SaveChangesAsync(); db.ChangeTracker.Clear(); var calc=new CalculadorCapacidadeVida(db,new RelogioCapacidade(t));
     foreach(var caso in new[]{0,1,2}) foreach(var delta in new[]{-1,0,1}) {
         var limite=t.AddMilliseconds(delta); DateTime? inicio=caso==0?limite:t.AddDays(-1); DateTime? fim=caso==1?limite:null; DateTime? cancelamento=caso==2?limite:null;
         await db.AssinaturasVidasAdicionais.Where(x=>x.AssinaturaVidaAdicionalId==id).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.DataInicioVigencia,inicio).SetProperty(y=>y.DataFimVigencia,fim).SetProperty(y=>y.DataCancelamentoEfetivo,cancelamento));
         var cap=await calc.CalcularAsync(u); Assert.True(cap.Disponivel); Assert.Equal((caso==0?delta<=0:delta>0)?1:0,cap.VidasAdicionais);
     }
 });
 [Fact] public Task InativacaoLiberaVaga()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var antes=(await r.ObterAsync(u,id))!;var res=await r.InativarAsync(u,id,new(){VersaoRegistro=antes.VersaoRegistro});Assert.Equal(StatusAtivacaoVida.Sucesso,res.Status);Assert.Equal((byte)StatusVidaEnum.Inativa,res.Vida!.StatusVida);Assert.Equal(antes.Nome,res.Vida.Nome);Assert.False(antes.VersaoRegistro.SequenceEqual(res.Vida.VersaoRegistro));Assert.Equal(0,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);Assert.NotNull((await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id)).DataInativacao);Assert.Single(await db.ParticipantesVidaHistorico.Where(x=>x.VidaId==id).ToListAsync());
 });
 [Theory][InlineData(PapelParticipanteVidaEnum.Editor)][InlineData(PapelParticipanteVidaEnum.Leitor)] public Task InativacaoPermissao(PapelParticipanteVidaEnum papel)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=papel,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();Assert.Equal(StatusAtivacaoVida.NaoPermitida,(await r.InativarAsync(outro,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);
 });
 [Fact] public Task InativacaoTerceiro()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;Assert.Equal(StatusAtivacaoVida.NaoEncontrado,(await r.InativarAsync(outro,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);});
 [Fact] public Task InativacaoVersaoAntiga()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;var antiga=v.VersaoRegistro.ToArray();antiga[0]^=1;Assert.Equal(StatusAtivacaoVida.VersaoDesatualizada,(await r.InativarAsync(u,id,new(){VersaoRegistro=antiga})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task InativacaoRepetida()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;var a=await r.InativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro});Assert.Equal(StatusAtivacaoVida.Sucesso,a.Status);Assert.Equal(StatusAtivacaoVida.EstadoInvalido,(await r.InativarAsync(u,id,new(){VersaoRegistro=a.Vida!.VersaoRegistro})).Status);Assert.Equal(a.Vida!.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task InativacaoNaLixeira()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var l=await ExcluirTeste(r,u,id);Assert.Equal(StatusAtivacaoVida.NaoEncontrado,(await r.InativarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);Assert.NotNull(await r.ObterLixeiraAsync(u,id));});
 [Theory][InlineData(false)][InlineData(true)] public Task InativacaoSemCapacidade(bool desconhecida)=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;if(desconhecida)await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.DataInicioVigencia,(DateTime?)null));else await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.StatusAssinatura,"SUSPENSA"));Assert.Equal(StatusAtivacaoVida.Sucesso,(await r.InativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);});
 [Fact] public Task InativacaoPreservaConvite()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var c=ConviteTeste(id,u,StatusConviteVidaEnum.Pendente);c.DataExpiracao=DateTime.UtcNow.AddDays(2);db.ConvitesVida.Add(c);await db.SaveChangesAsync();db.ChangeTracker.Clear();var v=(await r.ObterAsync(u,id))!;Assert.Equal(StatusAtivacaoVida.Sucesso,(await r.InativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);var salvo=await db.ConvitesVida.AsNoTracking().SingleAsync(x=>x.ConviteId==c.ConviteId);Assert.Equal(StatusConviteVidaEnum.Pendente,salvo.StatusConvite);Assert.Null(salvo.DataRevogacao);Assert.Single(await db.ParticipantesVidaHistorico.Where(x=>x.VidaId==id).ToListAsync());});

 private static async Task<VidaResponse> InativarParaReativacao(VidaRepository r,Guid u,Guid id){var v=(await r.ObterAsync(u,id))!;var a=await r.InativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro});Assert.Equal(StatusAtivacaoVida.Sucesso,a.Status);return a.Vida!;}
 [Fact] public Task ReativacaoComVaga()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);var v=await InativarParaReativacao(r,u,id);var a=await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro});Assert.Equal(StatusAtivacaoVida.Sucesso,a.Status);Assert.Equal((byte)StatusVidaEnum.Ativa,a.Vida!.StatusVida);Assert.False(v.VersaoRegistro.SequenceEqual(a.Vida.VersaoRegistro));Assert.Null((await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id)).DataInativacao);Assert.Equal(1,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });
 [Theory][InlineData(PapelParticipanteVidaEnum.Editor)][InlineData(PapelParticipanteVidaEnum.Leitor)] public Task ReativacaoPermissao(PapelParticipanteVidaEnum papel)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var id=await Criar(r,u);db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=papel,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();var v=await InativarParaReativacao(r,u,id);Assert.Equal(StatusAtivacaoVida.NaoEncontrado,(await r.ReativarAsync(outro,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);
 });
 [Fact] public Task ReativacaoTerceiro()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=await InativarParaReativacao(r,u,id);Assert.Equal(StatusAtivacaoVida.NaoEncontrado,(await r.ReativarAsync(outro,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task ReativacaoVersaoAntiga()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var antiga=(await r.ObterAsync(u,id))!.VersaoRegistro;var v=await InativarParaReativacao(r,u,id);Assert.Equal(StatusAtivacaoVida.VersaoDesatualizada,(await r.ReativarAsync(u,id,new(){VersaoRegistro=antiga})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task ReativacaoJaAtiva()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=(await r.ObterAsync(u,id))!;Assert.Equal(StatusAtivacaoVida.EstadoInvalido,(await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task ReativacaoNaLixeira()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var l=await ExcluirTeste(r,u,id);Assert.Equal(StatusAtivacaoVida.NaoEncontrado,(await r.ReativarAsync(u,id,new(){VersaoRegistro=l.VersaoRegistro})).Status);Assert.Equal(l.VersaoRegistro,(await r.ObterLixeiraAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task ReativacaoSemVaga()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=await InativarParaReativacao(r,u,id);var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);for(int i=0;i<limite;i++)await Criar(r,u);Assert.Equal(StatusAtivacaoVida.LimiteAtingido,(await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Theory][InlineData(false)][InlineData(true)] public Task ReativacaoSemCapacidade(bool desconhecida)=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var v=await InativarParaReativacao(r,u,id);if(desconhecida)await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.DataInicioVigencia,(DateTime?)null));else await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.StatusAssinatura,"SUSPENSA"));Assert.Equal(desconhecida?StatusAtivacaoVida.CapacidadeIndisponivel:StatusAtivacaoVida.LimiteAtingido,(await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);});
 [Fact] public Task ReativacaoRestabeleceAcesso()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=PapelParticipanteVidaEnum.Editor,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();Assert.NotNull(await r.ObterAsync(outro,id));var v=await InativarParaReativacao(r,u,id);Assert.Null(await r.ObterAsync(outro,id));Assert.Empty((await r.ListarAsync(outro,new VidaFiltro(IncluirInativas:true)))!.Vidas);Assert.Equal(StatusAtivacaoVida.Sucesso,(await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.NotNull(await r.ObterAsync(outro,id));var p=await db.ParticipantesVida.AsNoTracking().SingleAsync(x=>x.VidaId==id&&x.UsuarioId==outro);Assert.Equal(PapelParticipanteVidaEnum.Editor,p.Papel);Assert.Equal(StatusParticipacaoVidaEnum.Ativo,p.StatusParticipacao);Assert.Equal(0,(await r.ListarAsync(outro,new()))!.Capacidade.VidasUtilizadas);});
 [Fact] public Task ReativacaoPreservaDadosConvites()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var antes=(await r.ObterAsync(u,id))!;var c=ConviteTeste(id,u,StatusConviteVidaEnum.Pendente);c.DataExpiracao=DateTime.UtcNow.AddDays(2);db.ConvitesVida.Add(c);await db.SaveChangesAsync();db.ChangeTracker.Clear();var original=await db.ConvitesVida.AsNoTracking().SingleAsync(x=>x.ConviteId==c.ConviteId);var v=await InativarParaReativacao(r,u,id);var a=await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro});Assert.Equal(StatusAtivacaoVida.Sucesso,a.Status);Assert.Equal(antes.Nome,a.Vida!.Nome);Assert.Equal(antes.Descricao,a.Vida.Descricao);Assert.Equal(antes.DataCriacao,a.Vida.DataCriacao);var salvo=await db.ConvitesVida.AsNoTracking().SingleAsync(x=>x.ConviteId==c.ConviteId);Assert.Equal(original.StatusConvite,salvo.StatusConvite);Assert.Equal(original.DataExpiracao,salvo.DataExpiracao);Assert.Equal(original.TokenHash,salvo.TokenHash);Assert.Null(salvo.DataRevogacao);Assert.Single(await db.ParticipantesVidaHistorico.Where(x=>x.VidaId==id).ToListAsync());});
 private static async Task<Guid[]> PrepararAdequacao(ParallelMeDbContext db,Guid u){
 var r=Repo(db);var a=await db.Assinaturas.AsNoTracking().SingleAsync(x=>x.UsuarioId==u);var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);var t=DateTime.UtcNow;
 for(int i=0;i<2;i++)db.AssinaturasVidasAdicionais.Add(new(){AssinaturaVidaAdicionalId=Guid.NewGuid(),AssinaturaId=a.AssinaturaId,StatusAdicional="ATIVA",ValorMensal=10,DataCriacao=t,DataInicioVigencia=t.AddDays(-1)});
 await db.SaveChangesAsync();db.ChangeTracker.Clear();var ids=new List<Guid>();for(int i=0;i<limite+2;i++){var id=await Criar(r,u);ids.Add(id);await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DataCriacao,t.AddDays(i-limite-3)));}
 await db.AssinaturasVidasAdicionais.Where(x=>x.AssinaturaId==a.AssinaturaId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusAdicional,"CANCELADA"));return ids.ToArray();}
 private static async Task VerificarAdequacao(ParallelMeDbContext db,Guid[] ids,Guid[] inativadas,Dictionary<Guid,Vida> antes){
 var salvas=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToListAsync();Assert.Equal(ids.Length,salvas.Count);
 foreach(var v in salvas){var original=antes[v.VidaId];Assert.Equal(original.Nome,v.Nome);Assert.Equal(original.DataCriacao,v.DataCriacao);Assert.Equal(original.Descricao,v.Descricao);if(inativadas.Contains(v.VidaId)){Assert.Equal(StatusVidaEnum.Inativa,v.StatusVida);Assert.NotNull(v.DataInativacao);Assert.Equal(v.DataInativacao,v.DataAlteracao);Assert.False(original.VersaoRegistro.SequenceEqual(v.VersaoRegistro));}else{Assert.Equal(original.StatusVida,v.StatusVida);Assert.Equal(original.DataInativacao,v.DataInativacao);Assert.Equal(original.VersaoRegistro,v.VersaoRegistro);}}
 }
 [Fact] public Task AdequacaoCapacidadeSuficiente()=>Executar(async(db,u,outro)=>{var r=Repo(db);var id=await Criar(r,u);var ids=new[]{id};var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);var res=await r.AdequarExcedentesAsync(u);Assert.True(res.Disponivel);Assert.Empty(res.Inativadas);await VerificarAdequacao(db,ids,Array.Empty<Guid>(),antes);});
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)] public Task AdequacaoSelecao(int modo)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var ids=await PrepararAdequacao(db,u);var outroId=await Criar(r,outro);var todos=ids.Append(outroId).ToArray();var antes=await db.Vidas.AsNoTracking().Where(x=>todos.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);
 Guid[]? manter=modo==2?ids.Skip(2).ToArray():modo==3?new[]{ids[^1]}:null;var preservadas=modo==2?ids.Skip(2).ToArray():modo==3?ids.Take(ids.Length-3).Append(ids[^1]).ToArray():ids.Take(ids.Length-2).ToArray();var esperadas=ids.Except(preservadas).ToArray();
 var res=await r.AdequarExcedentesAsync(u,manter);Assert.True(res.Disponivel);Assert.Equal(2,res.Inativadas.Count);Assert.True(esperadas.ToHashSet().SetEquals(res.Inativadas));await VerificarAdequacao(db,todos,esperadas,antes);Assert.Equal(ids.Length-2,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);Assert.Equal(ids.Length,await db.ParticipantesVida.CountAsync(x=>ids.Contains(x.VidaId)&&x.UsuarioId==u));Assert.Equal(ids.Length,await db.ParticipantesVidaHistorico.CountAsync(x=>ids.Contains(x.VidaId)));});
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)] public Task AdequacaoEscolhaInvalida(int modo)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var ids=await PrepararAdequacao(db,u);var outroId=await Criar(r,outro);if(modo==3)await InativarParaReativacao(r,u,ids[0]);var todos=ids.Append(outroId).ToArray();var antes=await db.Vidas.AsNoTracking().Where(x=>todos.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);var manter=modo switch{0=>ids,1=>new[]{ids[0],ids[0]},2=>new[]{outroId},_=>new[]{ids[0]}};
 await Assert.ThrowsAsync<DadosInvalidosException>(()=>r.AdequarExcedentesAsync(u,manter));await VerificarAdequacao(db,todos,Array.Empty<Guid>(),antes);});
 [Theory][InlineData(false)][InlineData(true)] public Task AdequacaoSemCapacidade(bool desconhecida)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var ids=await PrepararAdequacao(db,u);var outroId=await Criar(r,outro);var todos=ids.Append(outroId).ToArray();var antes=await db.Vidas.AsNoTracking().Where(x=>todos.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);
 if(desconhecida)await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DataInicioVigencia,(DateTime?)null));else await db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusAssinatura,"SUSPENSA"));
 var res=await r.AdequarExcedentesAsync(u);Assert.Equal(!desconhecida,res.Disponivel);Assert.True((desconhecida?Array.Empty<Guid>():ids).ToHashSet().SetEquals(res.Inativadas));await VerificarAdequacao(db,todos,desconhecida?Array.Empty<Guid>():ids,antes);});
 [Fact] public Task AdequacaoReexecucao()=>Executar(async(db,u,outro)=>{var r=Repo(db);var ids=await PrepararAdequacao(db,u);var primeira=await r.AdequarExcedentesAsync(u);Assert.True(primeira.Disponivel);Assert.Equal(2,primeira.Inativadas.Count);var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);var segunda=await r.AdequarExcedentesAsync(u);Assert.True(segunda.Disponivel);Assert.Empty(segunda.Inativadas);await VerificarAdequacao(db,ids,Array.Empty<Guid>(),antes);});
 private static async Task<T[]> Disputar<T>(Func<VidaRepository,Task<T>> primeira,Func<VidaRepository,Task<T>> segunda){
 var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
 async Task<T> Rodar(Func<VidaRepository,Task<T>> acao){await using var ctx=Abrir();await inicio.Task;return await acao(Repo(ctx));}
 var a=Rodar(primeira);var b=Rodar(segunda);inicio.SetResult();return await Task.WhenAll(a,b);
 }
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)] public Task ConcorrenciaAtivacaoUltimaVaga(int modo)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var a=await Criar(r,u);var va=await InativarParaReativacao(r,u,a);
 var b=await Criar(r,u);VidaResponse? vb=null;VidaLixeiraResponse? lb=null;
 if(modo==2)lb=await ExcluirTeste(r,u,b);else vb=await InativarParaReativacao(r,u,b);
 var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);for(int i=0;i<limite-1;i++)await Criar(r,u);
 async Task<bool> Reativar(VidaRepository repo,Guid id,byte[] versao){var res=await repo.ReativarAsync(u,id,new(){VersaoRegistro=versao});Assert.Contains(res.Status,new[]{StatusAtivacaoVida.Sucesso,StatusAtivacaoVida.LimiteAtingido});return res.Status==StatusAtivacaoVida.Sucesso;}
 var resultados=await Disputar<bool>(repo=>Reativar(repo,a,va.VersaoRegistro),async repo=>{
 if(modo==0)return await Reativar(repo,b,vb!.VersaoRegistro);
 if(modo==1){var res=await repo.CriarAsync(u,new(){Nome="Concorrente"});Assert.Contains(res.Status,new[]{StatusCriacaoVida.Sucesso,StatusCriacaoVida.LimiteAtingido});return res.Status==StatusCriacaoVida.Sucesso;}
 var rec=await repo.RecuperarAsync(u,b,new(){VersaoRegistro=lb!.VersaoRegistro});Assert.Contains(rec.Status,new[]{StatusRecuperacaoVida.Sucesso,StatusRecuperacaoVida.LimiteAtingido});return rec.Status==StatusRecuperacaoVida.Sucesso;
 });Assert.Single(resultados,x=>x);Assert.Single(resultados,x=>!x);Assert.Equal(limite,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 var salvo=await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==a);Assert.Equal(resultados[0]?StatusVidaEnum.Ativa:StatusVidaEnum.Inativa,salvo.StatusVida);if(!resultados[0])Assert.Equal(va.VersaoRegistro,salvo.VersaoRegistro);
 });
 [Fact] public Task ConcorrenciaAtivacaoInativarReativar()=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var b=await Criar(r,u);var vb=await InativarParaReativacao(r,u,b);var a=await Criar(r,u);var va=(await r.ObterAsync(u,a))!;
 var limite=(await r.ListarAsync(u,new()))!.Capacidade.LimiteTotal!.Value;Assert.InRange(limite,2,100);for(int i=1;i<limite;i++)await Criar(r,u);
 var res=await Disputar<ResultadoAtivacaoVida>(repo=>repo.InativarAsync(u,a,new(){VersaoRegistro=va.VersaoRegistro}),repo=>repo.ReativarAsync(u,b,new(){VersaoRegistro=vb.VersaoRegistro}));
 Assert.Equal(StatusAtivacaoVida.Sucesso,res[0].Status);Assert.Contains(res[1].Status,new[]{StatusAtivacaoVida.Sucesso,StatusAtivacaoVida.LimiteAtingido});var sucesso=res[1].Status==StatusAtivacaoVida.Sucesso;
 Assert.Equal(limite-(sucesso?0:1),(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);var vidas=await db.Vidas.AsNoTracking().Where(x=>x.VidaId==a||x.VidaId==b).ToDictionaryAsync(x=>x.VidaId);Assert.Equal(StatusVidaEnum.Inativa,vidas[a].StatusVida);Assert.NotNull(vidas[a].DataInativacao);Assert.Equal(sucesso?StatusVidaEnum.Ativa:StatusVidaEnum.Inativa,vidas[b].StatusVida);if(sucesso)Assert.Null(vidas[b].DataInativacao);else Assert.Equal(vb.VersaoRegistro,vidas[b].VersaoRegistro);
 });
 [Fact] public Task ConcorrenciaAtivacaoAdequacoes()=>Executar(async(db,u,outro)=>{
 var ids=await PrepararAdequacao(db,u);var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);
 var res=await Disputar<ResultadoAdequacaoVida>(repo=>repo.AdequarExcedentesAsync(u),repo=>repo.AdequarExcedentesAsync(u));Assert.All(res,x=>Assert.True(x.Disponivel));Assert.Single(res,x=>x.Inativadas.Count==2);Assert.Single(res,x=>x.Inativadas.Count==0);Assert.True(ids.TakeLast(2).ToHashSet().SetEquals(res.SelectMany(x=>x.Inativadas)));await VerificarAdequacao(db,ids,ids.TakeLast(2).ToArray(),antes);Assert.Equal(ids.Length-2,(await Repo(db).ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });
 private sealed class FalhaAtivacaoTransacional(int quantidade):SaveChangesInterceptor{
 public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,int result,CancellationToken cancellationToken=default){Assert.NotNull(eventData.Context!.Database.CurrentTransaction);Assert.Equal(quantidade,result);throw new InvalidOperationException("Falha controlada de ativacao apos gravacao");}
 }
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)] public Task ConcorrenciaAtivacaoRollback(int modo)=>Executar(async(db,u,outro)=>{
 var r=Repo(db);var ids=modo==2?await PrepararAdequacao(db,u):new[]{await Criar(r,u)};if(modo==1)await InativarParaReativacao(r,u,ids[0]);
 var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);var usadas=(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas;
 await using(var ctx=Abrir(new FalhaAtivacaoTransacional(modo==2?2:1))){await ctx.Database.OpenConnectionAsync();Assert.Equal("ParallelMe_Test",await ctx.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());var repo=Repo(ctx);var ex=await Assert.ThrowsAsync<InvalidOperationException>(async()=>{if(modo==2)await repo.AdequarExcedentesAsync(u);else if(modo==1)await repo.ReativarAsync(u,ids[0],new(){VersaoRegistro=antes[ids[0]].VersaoRegistro});else await repo.InativarAsync(u,ids[0],new(){VersaoRegistro=antes[ids[0]].VersaoRegistro});});Assert.Equal("Falha controlada de ativacao apos gravacao",ex.Message);}
 await VerificarAdequacao(db,ids,Array.Empty<Guid>(),antes);var depois=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToListAsync();Assert.All(depois,v=>Assert.Equal(antes[v.VidaId].DataAlteracao,v.DataAlteracao));Assert.Equal(usadas,(await r.ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);Assert.Equal(ids.Length,await db.ParticipantesVida.CountAsync(x=>ids.Contains(x.VidaId)));Assert.Equal(ids.Length,await db.ParticipantesVidaHistorico.CountAsync(x=>ids.Contains(x.VidaId)));
 });
 private sealed class FalhaConsultaCapacidade(int etapa):DbCommandInterceptor {
  public int Ocorrencias {get;private set;}
  public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(System.Data.Common.DbCommand command,CommandEventData eventData,InterceptionResult<System.Data.Common.DbDataReader> result,CancellationToken cancellationToken=default){
   var sql=command.CommandText;var alvo=etapa switch{0=>sql.Contains("COUNT(",StringComparison.OrdinalIgnoreCase)&&sql.Contains("[vidas].[Participantes]",StringComparison.OrdinalIgnoreCase)&&sql.Contains("[Vidas]",StringComparison.OrdinalIgnoreCase),1=>sql.Contains("[Assinaturas]",StringComparison.OrdinalIgnoreCase),2=>sql.Contains("[Planos]",StringComparison.OrdinalIgnoreCase),_=>sql.Contains("[AssinaturasVidasAdicionais]",StringComparison.OrdinalIgnoreCase)};
   if(alvo){Ocorrencias++;throw new TimeoutException("Falha controlada na consulta de capacidade");}return base.ReaderExecutingAsync(command,eventData,result,cancellationToken);
  }
 }
 [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)] public Task ProtecaoCapacidadeConsulta(int etapa)=>Executar(async(db,u,outro)=>{
  var id=await Criar(Repo(db),u);var falha=new FalhaConsultaCapacidade(etapa);await using var ctx=Abrir(falha);var cap=await new CalculadorCapacidadeVida(ctx).CalcularAsync(u);
  Assert.Equal(1,falha.Ocorrencias);Assert.False(cap.Disponivel);Assert.False(cap.Provisoria);Assert.False(cap.PodeCriarVida);Assert.Null(cap.LimiteTotal);Assert.Null(cap.VidasIncluidas);Assert.Null(cap.VidasAdicionais);Assert.Null(cap.VidasDisponiveis);Assert.Equal(etapa==0?(int?)null:1,cap.VidasUtilizadas);Assert.NotNull(await Repo(db).ObterAsync(u,id));
 });
 [Fact] public Task ProtecaoCapacidadeCriacao()=>Executar(async(db,u,outro)=>{
  var id=await Criar(Repo(db),u);var antes=await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id);var falha=new FalhaConsultaCapacidade(0);
  await using(var ctx=Abrir(falha)){var res=await Repo(ctx).CriarAsync(u,new(){Nome="Bloqueada"});Assert.Equal(StatusCriacaoVida.CapacidadeIndisponivel,res.Status);Assert.Null(res.Id);Assert.Equal(1,falha.Ocorrencias);}
  Assert.Equal(1,await db.ParticipantesVida.CountAsync(x=>x.UsuarioId==u));Assert.Equal(antes.VersaoRegistro,(await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id)).VersaoRegistro);Assert.Single(await db.ParticipantesVidaHistorico.Where(x=>x.VidaId==id).ToListAsync());
 });
 [Fact] public Task ProtecaoCapacidadeAdequacao()=>Executar(async(db,u,outro)=>{
  var ids=await PrepararAdequacao(db,u);var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);var falha=new FalhaConsultaCapacidade(0);
  await using(var ctx=Abrir(falha)){var res=await Repo(ctx).AdequarExcedentesAsync(u);Assert.False(res.Disponivel);Assert.Empty(res.Inativadas);Assert.Equal(1,falha.Ocorrencias);}
  await VerificarAdequacao(db,ids,Array.Empty<Guid>(),antes);Assert.Equal(ids.Length,await db.ParticipantesVida.CountAsync(x=>ids.Contains(x.VidaId)));Assert.Equal(ids.Length,await db.ParticipantesVidaHistorico.CountAsync(x=>ids.Contains(x.VidaId)));
 });
 [Fact] public Task ProtecaoCapacidadeEdicao()=>Executar(async(db,u,outro)=>{
  var r=Repo(db);var id=await Criar(r,u);var antes=(await r.ObterAsync(u,id))!;var falha=new FalhaConsultaCapacidade(0);await using var ctx=Abrir(falha);var repo=Repo(ctx);
  var cap=await repo.ObterCapacidadeAsync(u);Assert.NotNull(cap);Assert.False(cap.Disponivel);Assert.Equal(1,falha.Ocorrencias);
  var res=await repo.EditarAsync(u,id,Edicao(antes) with {Nome="Editada sem capacidade"});Assert.Equal(StatusEdicaoVida.Sucesso,res.Status);Assert.Equal(1,falha.Ocorrencias);var depois=(await r.ObterAsync(u,id))!;Assert.Equal("Editada sem capacidade",depois.Nome);Assert.False(antes.VersaoRegistro.SequenceEqual(depois.VersaoRegistro));Assert.Equal(antes.StatusVida,depois.StatusVida);
 });
 [Fact] public Task ProtecaoCapacidadeDesempate()=>Executar(async(db,u,outro)=>{
  var ids=await PrepararAdequacao(db,u);var data=DateTime.UtcNow.AddDays(-10);await db.Vidas.Where(x=>ids.Contains(x.VidaId)).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.DataCriacao,data));
  var ordem=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).OrderBy(x=>x.VidaId).Select(x=>x.VidaId).ToArrayAsync();var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);var esperadas=ordem.TakeLast(2).ToArray();var res=await Repo(db).AdequarExcedentesAsync(u);Assert.True(res.Disponivel);Assert.Equal(esperadas,res.Inativadas.ToArray());await VerificarAdequacao(db,ids,esperadas,antes);
 });
 [Theory]
 [InlineData(PapelParticipanteVidaEnum.Editor)]
 [InlineData(PapelParticipanteVidaEnum.Leitor)]
 public Task RevisaoSegurancaCategoriaCompartilhada(PapelParticipanteVidaEnum papel) => Executar(async (db,u,outro) =>
 {
     var c = new CategoriaVida { CategoriaVidaId=Guid.NewGuid(), UsuarioId=u, Nome="Teste "+Guid.NewGuid().ToString("N"), Ativa=true, DataCriacao=DateTime.UtcNow };
     db.CategoriasVida.Add(c); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     var r=Repo(db); var id=await Criar(r,u,c.CategoriaVidaId);
     db.ParticipantesVida.Add(new(){ParticipanteId=Guid.NewGuid(),VidaId=id,UsuarioId=outro,Papel=papel,StatusParticipacao=StatusParticipacaoVidaEnum.Ativo,DataEntrada=DateTime.UtcNow});
     await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     var categorias = new CategoriaVidaRepository(db,new ParallelMe.Application.Services.Admin.ParametroSistemaService(new ParallelMe.Infrastructure.Repositories.Admin.ParametroSistemaRepository(db)));
     foreach (var ativa in new[]{true,false})
     {
         await db.CategoriasVida.Where(x=>x.CategoriaVidaId==c.CategoriaVidaId).ExecuteUpdateAsync(x=>x.SetProperty(y=>y.Ativa,ativa));
         var v=await r.ObterAsync(outro,id); Assert.NotNull(v);
         Assert.Equal(new VidaCategoriaResponse(c.CategoriaVidaId,c.Nome,ativa),v.Categoria);
         var lista=await r.ListarAsync(outro,new VidaFiltro(SomenteCompartilhadas:true)); Assert.NotNull(lista);
         Assert.Equal(v.Categoria,Assert.Single(lista.Vidas).Categoria);
         Assert.Null(await categorias.ObterAsync(outro,c.CategoriaVidaId));
         Assert.DoesNotContain((await categorias.ListarAsync(outro,true))!,x=>x.CategoriaVidaId==c.CategoriaVidaId);
     }
 });

 [Theory]
 [InlineData(false,0)] [InlineData(false,1)] [InlineData(false,2)]
 [InlineData(true,0)] [InlineData(true,1)] [InlineData(true,2)]
 public Task RevisaoTransacionalProtecoes(bool editar,int modo) => Executar(async (db,u,outro) =>
 {
        var r = Repo(db);
        var id = editar ? await Criar(r,u) : Guid.Empty;
        var anterior = editar ? await r.ObterAsync(u,id) : null;
        async Task Operar()
        {
            if (editar) await r.EditarAsync(u,id,Edicao(anterior!) with { Nome = "Alterado" });
            else await r.CriarAsync(u,new(){Nome="Rejeitada"});
        }
        async Task Rejeitar()
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(Operar);
            Assert.Equal("Operação requer transação própria e contexto sem alterações pendentes.", ex.Message);
        }
        if (modo == 0)
        {
            var pendente = new ParallelMe.Domain.Entities.Vidas.CategoriaVida { CategoriaVidaId = Guid.NewGuid(), UsuarioId = u, Nome = "Pendente", Ativa = true, DataCriacao = DateTime.UtcNow };
            db.CategoriasVida.Add(pendente);
            await Rejeitar();
            Assert.Equal(EntityState.Added, db.Entry(pendente).State);
            db.Entry(pendente).State = EntityState.Detached;
            Assert.False(await db.CategoriasVida.AnyAsync(x => x.CategoriaVidaId == pendente.CategoriaVidaId));
        }
        else if (modo == 1)
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rejeitar();
            Assert.Same(tx, db.Database.CurrentTransaction);
            await tx.RollbackAsync();
        }
        else
        {
            using var tx = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeOption.RequiresNew, System.Transactions.TransactionScopeAsyncFlowOption.Enabled);
            var ambiente = System.Transactions.Transaction.Current;
            await Rejeitar();
            Assert.Equal(ambiente, System.Transactions.Transaction.Current);
            Assert.Equal(System.Transactions.TransactionStatus.Active, ambiente!.TransactionInformation.Status);
        }
        var lista = (await r.ListarAsync(u,new()))!.Vidas;
        Assert.Equal(editar ? 1 : 0, lista.Count);
        if (editar)
        {
            var atual = Assert.Single(lista);
            Assert.Equal(anterior!.Nome, atual.Nome);
            Assert.Equal(anterior.VersaoRegistro, atual.VersaoRegistro);
        }
 });
 private sealed class CancelarAposPersistencia(CancellationTokenSource fonte) : SaveChangesInterceptor
 {
     public Guid VidaId;
     public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,int result,CancellationToken cancellationToken=default)
     {
         VidaId = eventData.Context!.ChangeTracker.Entries<Vida>().Single().Entity.VidaId;
         fonte.Cancel();
         cancellationToken.ThrowIfCancellationRequested();
         return ValueTask.FromResult(result);
     }
 }
 [Fact] public Task RevisaoTransacionalCancelamento() => Executar(async(db,u,outro)=>
 {
     using var fonte = new CancellationTokenSource();
     var interceptor = new CancelarAposPersistencia(fonte);
     await using(var ctx = Abrir(interceptor))
     {
         await ctx.Database.OpenConnectionAsync();
         Assert.Equal("ParallelMe_Test",ctx.Database.GetDbConnection().Database);
         await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>Repo(ctx).CriarAsync(u,new(){Nome="Cancelada"},fonte.Token));
         Assert.False(ctx.ChangeTracker.HasChanges());
         Assert.Null(ctx.Database.CurrentTransaction);
     }
     Assert.NotEqual(Guid.Empty,interceptor.VidaId);
     Assert.False(await db.Vidas.AnyAsync(x=>x.VidaId==interceptor.VidaId));
     Assert.False(await db.ParticipantesVida.AnyAsync(x=>x.VidaId==interceptor.VidaId));
     Assert.False(await db.ParticipantesVidaHistorico.AnyAsync(x=>x.VidaId==interceptor.VidaId));
     Assert.Equal(0,(await Repo(db).ListarAsync(u,new()))!.Capacidade.VidasUtilizadas);
 });

 private static void ConferirCapacidadeInconsistente(VidaCapacidadeResponse c,int usadas){
     Assert.False(c.Disponivel);Assert.False(c.Provisoria);Assert.False(c.PodeCriarVida);
     Assert.Null(c.VidasIncluidas);Assert.Null(c.VidasAdicionais);Assert.Null(c.LimiteTotal);Assert.Null(c.VidasDisponiveis);Assert.Equal(usadas,c.VidasUtilizadas);
 }
 private static async Task AdicionalSemInicio(ParallelMeDbContext db,Guid u,string status="ATIVA",bool encerrado=false,bool cancelado=false){
     var a=await db.Assinaturas.AsNoTracking().SingleAsync(x=>x.UsuarioId==u);var agora=DateTime.UtcNow;
     db.AssinaturasVidasAdicionais.Add(new AssinaturaVidaAdicional{AssinaturaVidaAdicionalId=Guid.NewGuid(),AssinaturaId=a.AssinaturaId,StatusAdicional=status,ValorMensal=10,DataCriacao=agora.AddDays(-3),DataInicioVigencia=null,DataFimVigencia=encerrado?agora.AddDays(-1):null,DataCancelamentoEfetivo=cancelado?agora.AddDays(-1):null,CancelamentoAgendado=status=="CANCELAMENTO_AGENDADO"});
     await db.SaveChangesAsync();db.ChangeTracker.Clear();
 }
 private static Task AtrasoSemTolerancia(ParallelMeDbContext db,Guid u,bool cancelado=false)=>db.Assinaturas.Where(x=>x.UsuarioId==u).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.StatusAssinatura,"EM_ATRASO").SetProperty(a=>a.DataFimToleranciaPagamento,(DateTime?)null).SetProperty(a=>a.DataCancelamentoEfetivo,cancelado?(DateTime?)DateTime.UtcNow.AddDays(-1):null));
 [Theory]
 [InlineData("CANCELAMENTO_AGENDADO",false,false,false)]
 [InlineData("ATIVA",true,false,true)]
 [InlineData("ATIVA",false,true,true)]
 [InlineData("PENDENTE",false,false,true)]
 [InlineData("SUSPENSA",false,false,true)]
 [InlineData("CANCELADA",false,false,true)]
 public Task RevisaoCapacidadeAdicional(string status,bool encerrado,bool cancelado,bool disponivel)=>Executar(async(db,u,outro)=>{
     await AdicionalSemInicio(db,u,status,encerrado,cancelado);var c=await new CalculadorCapacidadeVida(db).CalcularAsync(u);
     if(!disponivel) ConferirCapacidadeInconsistente(c,0);
     else {Assert.True(c.Disponivel);Assert.Equal(0,c.VidasAdicionais);Assert.Equal(c.VidasIncluidas,c.LimiteTotal);}
 });
 [Fact] public Task RevisaoCapacidadeAtrasoCancelado()=>Executar(async(db,u,outro)=>{
     await AtrasoSemTolerancia(db,u,true);var c=await new CalculadorCapacidadeVida(db).CalcularAsync(u);Assert.True(c.Disponivel);Assert.Equal(0,c.LimiteTotal);Assert.False(c.PodeCriarVida);
 });
 [Theory][InlineData(false)][InlineData(true)] public Task RevisaoCapacidadeAdequacao(bool atraso)=>Executar(async(db,u,outro)=>{
     var ids=await PrepararAdequacao(db,u);var antes=await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToDictionaryAsync(x=>x.VidaId);
     if(atraso) await AtrasoSemTolerancia(db,u);else await AdicionalSemInicio(db,u);
     ConferirCapacidadeInconsistente(await new CalculadorCapacidadeVida(db).CalcularAsync(u),ids.Length);
     var res=await Repo(db).AdequarExcedentesAsync(u);Assert.False(res.Disponivel);Assert.Empty(res.Inativadas);
     await VerificarAdequacao(db,ids,Array.Empty<Guid>(),antes);
     foreach(var v in await db.Vidas.AsNoTracking().Where(x=>ids.Contains(x.VidaId)).ToListAsync()) Assert.Equal(antes[v.VidaId].DataAlteracao,v.DataAlteracao);
 });
 [Fact] public Task RevisaoCapacidadeCriacao()=>Executar(async(db,u,outro)=>{
     await AdicionalSemInicio(db,u);var res=await Repo(db).CriarAsync(u,new(){Nome="Bloqueada"});Assert.Equal(StatusCriacaoVida.CapacidadeIndisponivel,res.Status);Assert.Null(res.Id);Assert.False(await db.ParticipantesVida.AnyAsync(x=>x.UsuarioId==u));
 });
 [Fact] public Task RevisaoCapacidadeReativacao()=>Executar(async(db,u,outro)=>{
     var r=Repo(db);var id=await Criar(r,u);var v=await InativarParaReativacao(r,u,id);await AtrasoSemTolerancia(db,u);
     Assert.Equal(StatusAtivacaoVida.CapacidadeIndisponivel,(await r.ReativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterAsync(u,id))!.VersaoRegistro);
 });
 [Fact] public Task RevisaoCapacidadeRecuperacao()=>Executar(async(db,u,outro)=>{
     var r=Repo(db);var id=await Criar(r,u);var v=await ExcluirTeste(r,u,id);await AdicionalSemInicio(db,u);
     Assert.Equal(StatusRecuperacaoVida.CapacidadeIndisponivel,(await r.RecuperarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);Assert.Equal(v.VersaoRegistro,(await r.ObterLixeiraAsync(u,id))!.VersaoRegistro);
 });
}
