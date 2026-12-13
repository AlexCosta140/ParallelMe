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
public sealed class ParticipanteVidaSqlIntegrationTests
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
        finally { db.ChangeTracker.Clear(); var vidas=await db.ParticipantesVida.Where(p=>ids.Contains(p.UsuarioId) && p.Papel==PapelParticipanteVidaEnum.Proprietario).Select(p=>p.VidaId).ToListAsync(); await db.ParticipantesVidaHistorico.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.TransferenciasPropriedade.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.ConvitesVida.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.ParticipantesVida.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.Vidas.Where(p=>vidas.Contains(p.VidaId)).ExecuteDeleteAsync(); await db.CategoriasVida.Where(p=>p.UsuarioId.HasValue && ids.Contains(p.UsuarioId.Value)).ExecuteDeleteAsync(); await db.AssinaturasVidasAdicionais.Where(x=>db.Assinaturas.Any(a=>a.AssinaturaId==x.AssinaturaId && ids.Contains(a.UsuarioId))).ExecuteDeleteAsync(); await db.Assinaturas.Where(a=>ids.Contains(a.UsuarioId)).ExecuteDeleteAsync(); await db.Credenciais.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.Usuarios.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); }
    }
 private static VidaRepository Repo(ParallelMeDbContext db)=>new(db,new CalculadorCapacidadeVida(db),new ParallelMe.Application.Services.Admin.ParametroSistemaService(new ParallelMe.Infrastructure.Repositories.Admin.ParametroSistemaRepository(db)));
 private static async Task<Guid> Criar(VidaRepository r,Guid u,Guid? categoria=null){var a=await r.CriarAsync(u,new(){Nome="Teste",CategoriaVidaId=categoria});Assert.Equal(StatusCriacaoVida.Sucesso,a.Status);return a.Id!.Value;}

 private static async Task<(Guid Vida, Guid Participante)> Preparar(ParallelMeDbContext db, Guid dono, Guid outro, PapelParticipanteVidaEnum papel = PapelParticipanteVidaEnum.Editor)
 {
     var vida = await Criar(Repo(db), dono);
     var p = new ParticipanteVida { ParticipanteId=Guid.NewGuid(), VidaId=vida, UsuarioId=outro, Papel=papel, DataEntrada=DateTime.UtcNow };
     db.ParticipantesVida.Add(p); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
     return (vida,p.ParticipanteId);
 }
 private static async Task<Guid> Transferencia(ParallelMeDbContext db, Guid vida, Guid dono, Guid outro, bool expirada=false)
 {
     var t=new TransferenciaPropriedadeVida { TransferenciaId=Guid.NewGuid(), VidaId=vida, ProprietarioAtualUsuarioId=dono, DestinatarioUsuarioId=outro, DestinoProprietarioAtual=DestinoProprietarioTransferenciaEnum.PermanecerEditor, DataCriacao=DateTime.UtcNow.AddDays(-2), DataExpiracao=DateTime.UtcNow.AddDays(expirada?-1:1) };
     db.TransferenciasPropriedade.Add(t); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); return t.TransferenciaId;
 }
 [Theory]
 [InlineData(PapelParticipanteVidaEnum.Editor)]
 [InlineData(PapelParticipanteVidaEnum.Leitor)]
 public Task ListagemEPermissoes(PapelParticipanteVidaEnum papel)=>Executar(async(db,u,outro)=>{
     var (id,p)=await Preparar(db,u,outro,papel); var r=new ParticipanteVidaRepository(db);
     var lista=await r.ListarAsync(outro,id); Assert.NotNull(lista); Assert.Equal(2,lista.Participantes.Count);
     Assert.Equal(p,Assert.Single(lista.Participantes,x=>x.EhUsuarioAtual).ParticipanteId);
     Assert.Null(await r.ListarAsync(Guid.NewGuid(),id));
     Assert.Equal(StatusOperacaoParticipanteVida.NaoPermitida,(await r.RemoverAsync(outro,id,p)).Status);
     Assert.Equal(StatusOperacaoParticipanteVida.NaoPermitida,(await r.AlterarPapelAsync(outro,id,p,new(){Papel=3})).Status);
     Assert.Equal(StatusOperacaoParticipanteVida.NaoPermitida,(await r.SairAsync(u,id)).Status);
     Assert.Equal(1,await db.ParticipantesVidaHistorico.CountAsync(x=>x.VidaId==id));
 });
 [Fact] public Task AlteracaoEIdempotencia()=>Executar(async(db,u,outro)=>{
     var (id,p)=await Preparar(db,u,outro);var r=new ParticipanteVidaRepository(db);
     for(int i=0;i<2;i++) Assert.Equal(StatusOperacaoParticipanteVida.Sucesso,(await r.AlterarPapelAsync(u,id,p,new(){Papel=3})).Status);
     Assert.Equal(PapelParticipanteVidaEnum.Leitor,(await db.ParticipantesVida.AsNoTracking().SingleAsync(x=>x.ParticipanteId==p)).Papel);
     var h=await db.ParticipantesVidaHistorico.SingleAsync(x=>x.VidaId==id && x.TipoEvento==TipoEventoParticipanteVidaEnum.PapelAlterado);
     Assert.Equal(PapelParticipanteVidaEnum.Editor,h.PapelAnterior);Assert.Equal(PapelParticipanteVidaEnum.Leitor,h.PapelNovo);Assert.Equal(u,h.UsuarioResponsavelId);Assert.Equal(outro,h.UsuarioAfetadoId);
 });
 [Theory][InlineData(false,false)][InlineData(true,false)][InlineData(false,true)][InlineData(true,true)]
 public Task RemocaoOuSaidaRevogaTransferencia(bool sair,bool expirada)=>Executar(async(db,u,outro)=>{
     var (id,p)=await Preparar(db,u,outro);var t=await Transferencia(db,id,u,outro,expirada);var r=new ParticipanteVidaRepository(db);
     var res=sair?await r.SairAsync(outro,id):await r.RemoverAsync(u,id,p);Assert.Equal(StatusOperacaoParticipanteVida.Sucesso,res.Status);
     var atual=await db.ParticipantesVida.AsNoTracking().SingleAsync(x=>x.ParticipanteId==p);Assert.NotNull(atual.DataSaida);Assert.Equal(sair?StatusParticipacaoVidaEnum.SaiuDaVida:StatusParticipacaoVidaEnum.Removido,atual.StatusParticipacao);
     Assert.Null(await r.ListarAsync(outro,id));Assert.Single((await r.ListarAsync(u,id))!.Participantes);
     var tr=await db.TransferenciasPropriedade.AsNoTracking().SingleAsync(x=>x.TransferenciaId==t);Assert.Equal(expirada?StatusTransferenciaVidaEnum.Expirada:StatusTransferenciaVidaEnum.Revogada,tr.StatusTransferencia);
     Assert.Equal(expirada?null:(MotivoCancelamentoTransferenciaVidaEnum?)(sair?MotivoCancelamentoTransferenciaVidaEnum.SaidaVoluntariaDestinatario:MotivoCancelamentoTransferenciaVidaEnum.DestinatarioRemovido),tr.MotivoCancelamento);
     Assert.Equal(expirada?0:1,await db.ParticipantesVidaHistorico.CountAsync(x=>x.TransferenciaId==t && x.TipoEvento==TipoEventoParticipanteVidaEnum.TransferenciaCancelada));
     Assert.Equal(1,await db.ParticipantesVidaHistorico.CountAsync(x=>x.VidaId==id && x.TipoEvento==(sair?TipoEventoParticipanteVidaEnum.SaidaVoluntaria:TipoEventoParticipanteVidaEnum.ParticipanteRemovido)));
 });
 [Fact] public Task VidaInativa()=>Executar(async(db,u,outro)=>{
     var (id,p)=await Preparar(db,u,outro);var r=new ParticipanteVidaRepository(db);
     await db.Vidas.Where(x=>x.VidaId==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.StatusVida,StatusVidaEnum.Inativa).SetProperty(x=>x.DataInativacao,(DateTime?)DateTime.UtcNow));
     Assert.NotNull(await r.ListarAsync(u,id));Assert.Null(await r.ListarAsync(outro,id));
     Assert.Equal(StatusOperacaoParticipanteVida.Conflito,(await r.RemoverAsync(u,id,p)).Status);
     Assert.Equal(StatusOperacaoParticipanteVida.Conflito,(await r.AlterarPapelAsync(u,id,p,new(){Papel=3})).Status);
     Assert.Equal(StatusOperacaoParticipanteVida.Sucesso,(await r.SairAsync(outro,id)).Status);
 });
 private sealed class FalhaAposSalvar : SaveChangesInterceptor
 {
     public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,int result,CancellationToken cancellationToken=default)=>throw new InvalidOperationException("Falha controlada participante");
 }
 [Fact] public Task RollbackRemocaoETransferencia()=>Executar(async(db,u,outro)=>{
     var (id,p)=await Preparar(db,u,outro);var t=await Transferencia(db,id,u,outro);
     await using(var ctx=Abrir(new FalhaAposSalvar())){
         Assert.Equal("ParallelMe_Test",await ctx.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync());
         var ex=await Assert.ThrowsAsync<InvalidOperationException>(()=>new ParticipanteVidaRepository(ctx).RemoverAsync(u,id,p));Assert.Equal("Falha controlada participante",ex.Message);
     }
     Assert.Equal(StatusParticipacaoVidaEnum.Ativo,(await db.ParticipantesVida.AsNoTracking().SingleAsync(x=>x.ParticipanteId==p)).StatusParticipacao);
     Assert.Equal(StatusTransferenciaVidaEnum.Pendente,(await db.TransferenciasPropriedade.AsNoTracking().SingleAsync(x=>x.TransferenciaId==t)).StatusTransferencia);
     Assert.Equal(1,await db.ParticipantesVidaHistorico.CountAsync(x=>x.VidaId==id));
 });
 [Fact] public Task RemocoesConcorrentes()=>Executar(async(db,u,outro)=>{
     var (id,p)=await Preparar(db,u,outro);var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
     async Task<ResultadoOperacaoParticipanteVida> Remover(){await using var ctx=Abrir();await inicio.Task;return await new ParticipanteVidaRepository(ctx).RemoverAsync(u,id,p);}
     var a=Remover();var b=Remover();inicio.SetResult();var resultados=await Task.WhenAll(a,b);
     Assert.Single(resultados,x=>x.Status==StatusOperacaoParticipanteVida.Sucesso);Assert.Single(resultados,x=>x.Status==StatusOperacaoParticipanteVida.NaoEncontrado);
     Assert.Equal(1,await db.ParticipantesVidaHistorico.CountAsync(x=>x.VidaId==id && x.TipoEvento==TipoEventoParticipanteVidaEnum.ParticipanteRemovido));
 });
 [Fact] public Task HistoricoPaginadoPrivado()=>Executar(async(db,u,outro)=>{
 var (id,p)=await Preparar(db,u,outro);var r=new ParticipanteVidaRepository(db);
 await r.AlterarPapelAsync(u,id,p,new(){Papel=3});
 var a=await r.HistoricoAsync(u,id,new(1,1));var b=await r.HistoricoAsync(u,id,new(2,1));
 Assert.NotNull(a);Assert.NotNull(b);Assert.Equal(2,a.Total);Assert.NotEqual(Assert.Single(a.Eventos).ParticipanteHistoricoId,Assert.Single(b.Eventos).ParticipanteHistoricoId);
 Assert.Null(await r.HistoricoAsync(outro,id,new()));Assert.Null(await r.HistoricoAsync(Guid.NewGuid(),id,new()));
 var f=await r.HistoricoAsync(u,id,new(TipoEvento:6,UsuarioAfetadoId:outro));Assert.NotNull(f);Assert.Equal(1,f.Total);
 var json=System.Text.Json.JsonSerializer.Serialize((await r.ListarAsync(outro,id))!);Assert.DoesNotContain("Email",json);Assert.DoesNotContain("Credencial",json);Assert.DoesNotContain("DataNascimento",json);
 });
 [Theory][InlineData(false)][InlineData(true)] public Task RevogacaoPorEstado(bool lixeira)=>Executar(async(db,u,outro)=>{
 var (id,p)=await Preparar(db,u,outro);var t=await Transferencia(db,id,u,outro);var v=await db.Vidas.AsNoTracking().SingleAsync(x=>x.VidaId==id);
 if(lixeira)Assert.Equal(StatusExclusaoVida.Sucesso,(await Repo(db).SolicitarExclusaoAsync(u,id,new(){NomeConfirmacao=v.Nome,VersaoRegistro=v.VersaoRegistro})).Status);
 else Assert.Equal(StatusAtivacaoVida.Sucesso,(await Repo(db).InativarAsync(u,id,new(){VersaoRegistro=v.VersaoRegistro})).Status);
 var tr=await db.TransferenciasPropriedade.AsNoTracking().SingleAsync(x=>x.TransferenciaId==t);Assert.Equal(StatusTransferenciaVidaEnum.Revogada,tr.StatusTransferencia);Assert.Equal(lixeira?MotivoCancelamentoTransferenciaVidaEnum.VidaEncaminhadaParaLixeira:MotivoCancelamentoTransferenciaVidaEnum.VidaInativada,tr.MotivoCancelamento);
 Assert.Equal(1,await db.ParticipantesVidaHistorico.CountAsync(x=>x.TransferenciaId==t && x.TipoEvento==TipoEventoParticipanteVidaEnum.TransferenciaCancelada));
 });
 [Fact] public Task AlteracaoERemocaoConcorrentes()=>Executar(async(db,u,outro)=>{
 var (id,p)=await Preparar(db,u,outro);var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
 async Task<ResultadoOperacaoParticipanteVida> Operar(bool remover){await using var ctx=Abrir();await inicio.Task;var r=new ParticipanteVidaRepository(ctx);return remover?await r.RemoverAsync(u,id,p):await r.AlterarPapelAsync(u,id,p,new(){Papel=3});}
 var a=Operar(true);var b=Operar(false);inicio.SetResult();await Task.WhenAll(a,b);Assert.Equal(StatusOperacaoParticipanteVida.Sucesso,(await a).Status);Assert.Contains((await b).Status,new[]{StatusOperacaoParticipanteVida.Sucesso,StatusOperacaoParticipanteVida.NaoEncontrado});Assert.Equal(StatusParticipacaoVidaEnum.Removido,(await db.ParticipantesVida.AsNoTracking().SingleAsync(x=>x.ParticipanteId==p)).StatusParticipacao);
 });
}
