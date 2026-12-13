using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Infrastructure.Security;
namespace ParallelMe.Tests.Integration.Usuarios;
[Collection("Perfil SQL exclusivo")]
public sealed class OnboardingUsuarioSqlIntegrationTests
{
    private static ParallelMeDbContext Abrir() => new(new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL") ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;",o=>o.CommandTimeout(30)).Options);
    private static async Task Executar(Func<ParallelMeDbContext,Guid,Guid,string,Task> teste)
    {
        await using var db=Abrir(); await db.Database.OpenConnectionAsync(); Assert.Equal("ParallelMe_Test",db.Database.GetDbConnection().Database);
        var ids=new List<Guid>();
        var codigo="TESTE_"+Guid.NewGuid().ToString("N");
        try
        {
            for(int i=0;i<2;i++) { var h=new PasswordHasher().GerarHash("PreferenciaTeste123!abc"); var email=$"onboard-{Guid.NewGuid():N}@parallelme.local"; var u=Usuario.Criar("Nome","Teste",email,email.ToUpperInvariant(),new DateOnly(1990,1,1),"1.0",DateTime.UtcNow,"1.0",DateTime.UtcNow,h.PasswordHash,h.AlgoritmoHash,h.ParametrosHash); u.ConfirmarEmail(); ids.Add(u.UsuarioId); db.Usuarios.Add(u); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }
            await teste(db,ids[0],ids[1],codigo);
        }
        finally { db.ChangeTracker.Clear(); await db.ProgressoOnboarding.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.EtapasOnboarding.Where(e=>e.Codigo==codigo).ExecuteDeleteAsync(); await db.Credenciais.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.Usuarios.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); }
    }
    private static AcaoOnboardingRequest Acao(string a,int? n=null)=>new(){Acao=a,QuantidadeReaberturasEsperada=n};
    private static async Task<EtapaOnboarding> Criar(ParallelMeDbContext db,string codigo,string versao="1.0")
    {
        var e=new EtapaOnboarding {Codigo=codigo,Nome="Teste",Versao=versao,Ativa=true,PermitePular=true,DataCriacao=DateTime.UtcNow,Conteudo="{\"teste\":true}"}; db.EtapasOnboarding.Add(e); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); return e;
    }
    [Fact]
    public Task CicloEIsolamento()=>Executar(async(db,id,outro,codigo)=>{
        var e=await Criar(db,codigo); var r=new OnboardingUsuarioRepository(db); var k=e.EtapaOnboardingId;
        var inicial=await r.ObterAsync(id); Assert.NotNull(inicial); Assert.Equal("NAO_INICIADA",inicial.Etapas.Single(x=>x.EtapaOnboardingId==k).Status); Assert.False(await db.ProgressoOnboarding.AnyAsync(x=>x.UsuarioId==id));
        Assert.Equal(ResultadoAcaoOnboarding.Sucesso,await r.AplicarAsync(id,k,Acao("CONCLUIR"))); db.ChangeTracker.Clear();
        var p=await db.ProgressoOnboarding.AsNoTracking().SingleAsync(x=>x.UsuarioId==id); Assert.Equal(p.DataInicio,p.DataConclusao); Assert.NotNull(p.DataConclusao);
        Assert.Equal(ResultadoAcaoOnboarding.Sucesso,await r.AplicarAsync(id,k,Acao("REABRIR",0))); db.ChangeTracker.Clear();
        var a=await db.ProgressoOnboarding.AsNoTracking().SingleAsync(x=>x.UsuarioId==id);
        Assert.Equal(ResultadoAcaoOnboarding.Sucesso,await r.AplicarAsync(id,k,Acao("REABRIR",0))); db.ChangeTracker.Clear();
        var b=await db.ProgressoOnboarding.AsNoTracking().SingleAsync(x=>x.UsuarioId==id); Assert.Equal((short)1,b.QuantidadeReaberturas); Assert.Equal(p.DataConclusao,b.DataConclusao); Assert.Equal(a.DataAlteracao,b.DataAlteracao); Assert.Equal(a.DataReabertura,b.DataReabertura); Assert.Equal("CONCLUIDA",b.Status);
        Assert.Equal("NAO_INICIADA",(await r.ObterAsync(outro))!.Etapas.Single(x=>x.EtapaOnboardingId==k).Status);
    });
    [Fact]
    public Task Versoes()=>Executar(async(db,id,outro,codigo)=>{
        var e=await Criar(db,codigo); var r=new OnboardingUsuarioRepository(db); Assert.Equal(ResultadoAcaoOnboarding.Sucesso,await r.AplicarAsync(id,e.EtapaOnboardingId,Acao("CONCLUIR"))); db.ChangeTracker.Clear();
        var nova=await Criar(db,codigo,"2.0"); await Assert.ThrowsAsync<InvalidOperationException>(()=>r.ObterAsync(id)); Assert.Equal(ResultadoAcaoOnboarding.Conflito,await r.AplicarAsync(id,nova.EtapaOnboardingId,Acao("INICIAR")));
        await db.EtapasOnboarding.Where(x=>x.EtapaOnboardingId==e.EtapaOnboardingId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Ativa,false));
        var dados=await r.ObterAsync(id); Assert.DoesNotContain(dados!.Etapas,x=>x.EtapaOnboardingId==e.EtapaOnboardingId); Assert.Equal("NAO_INICIADA",dados.Etapas.Single(x=>x.EtapaOnboardingId==nova.EtapaOnboardingId).Status);
        Assert.Equal(ResultadoAcaoOnboarding.NaoEncontrado,await r.AplicarAsync(id,e.EtapaOnboardingId,Acao("INICIAR"))); Assert.Equal("CONCLUIDA",(await db.ProgressoOnboarding.AsNoTracking().SingleAsync(x=>x.UsuarioId==id)).Status);
    });
    [Fact]
    public Task Concorrencia()=>Executar(async(db,id,outro,codigo)=>{
        var e=await Criar(db,codigo); var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<ResultadoAcaoOnboarding> Salvar(string acao,int? n=null){await using var ctx=Abrir(); await inicio.Task; return await new OnboardingUsuarioRepository(ctx).AplicarAsync(id,e.EtapaOnboardingId,Acao(acao,n));}
        var a=Salvar("CONCLUIR"); var b=Salvar("CONCLUIR"); inicio.SetResult(); Assert.All(await Task.WhenAll(a,b),x=>Assert.Equal(ResultadoAcaoOnboarding.Sucesso,x));
        Assert.Equal(1,await db.ProgressoOnboarding.CountAsync(x=>x.UsuarioId==id)); inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); a=Salvar("REABRIR",0); b=Salvar("REABRIR",0); inicio.SetResult(); Assert.All(await Task.WhenAll(a,b),x=>Assert.Equal(ResultadoAcaoOnboarding.Sucesso,x)); Assert.Equal((short)1,(await db.ProgressoOnboarding.AsNoTracking().SingleAsync(x=>x.UsuarioId==id)).QuantidadeReaberturas);
    });
    [Fact]
    public Task ConclusaoGeral()=>Executar(async(db,id,outro,codigo)=>{
        var e=await Criar(db,codigo); var r=new OnboardingUsuarioRepository(db); var inicial=await r.ObterAsync(id); Assert.NotNull(inicial);
        foreach(var etapa in inicial.Etapas.Where(x=>x.Obrigatoria)) Assert.Equal(ResultadoAcaoOnboarding.Sucesso,await r.AplicarAsync(id,etapa.EtapaOnboardingId,Acao("CONCLUIR")));
        var final=await r.ObterAsync(id); Assert.True(final!.Concluido); Assert.Equal(final.TotalObrigatorias,final.TotalObrigatoriasConcluidas); Assert.Equal("NAO_INICIADA",final.Etapas.Single(x=>x.EtapaOnboardingId==e.EtapaOnboardingId).Status);
    });
}
