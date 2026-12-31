using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Infrastructure.Security;
namespace ParallelMe.Tests.Integration.Usuarios;
[Collection("Perfil SQL exclusivo")]
public sealed class PreferenciasUsuarioSqlIntegrationTests
{
    private static ParallelMeDbContext Abrir() => new(new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL") ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;",o=>o.CommandTimeout(30)).Options);
    private static async Task Executar(Func<ParallelMeDbContext,Guid,Guid,Task> teste)
    {
        await using var db=Abrir(); await db.Database.OpenConnectionAsync(); Assert.Equal("ParallelMe_Test",db.Database.GetDbConnection().Database);
        var ids=new List<Guid>();
        try
        {
            for(int i=0;i<2;i++) { var h=new PasswordHasher().GerarHash("PreferenciaTeste123!abc"); var email=$"pref-{Guid.NewGuid():N}@parallelme.local"; var u=Usuario.Criar("Nome","Teste",email,email.ToUpperInvariant(),new DateOnly(1990,1,1),"1.0",DateTime.UtcNow,"1.0",DateTime.UtcNow,h.PasswordHash,h.AlgoritmoHash,h.ParametrosHash); u.ConfirmarEmail(); ids.Add(u.UsuarioId); db.Usuarios.Add(u); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }
            await teste(db,ids[0],ids[1]);
        }
        finally { db.ChangeTracker.Clear(); await db.PreferenciasConta.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.Credenciais.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.Usuarios.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); }
    }
    private static PreferenciasUsuarioResponse Padrao => PreferenciasUsuarioResponse.Padrao;
    [Fact]
    public Task CicloCompletoEIsolamento()=>Executar(async(db,id,outro)=>{
        var r=new PreferenciasUsuarioRepository(db); Assert.Equal(Padrao,await r.ObterAsync(id)); Assert.True(await r.AtualizarAsync(id,Padrao)); Assert.False(await db.PreferenciasConta.AnyAsync(p=>p.UsuarioId==id));
        var p=Padrao with {TemaAplicativo="ESCURO",EscalaTexto=1.25m}; Assert.True(await r.AtualizarAsync(id,p)); Assert.Equal(p,await r.ObterAsync(id));
        var criado=(await db.PreferenciasConta.AsNoTracking().SingleAsync(x=>x.UsuarioId==id)).DataCriacao;
        var q=p with {Idioma="en-US",FusoHorarioAutomatico=false,FusoHorarioId="America/Sao_Paulo"}; Assert.True(await r.AtualizarAsync(id,q)); Assert.Equal(q,await r.ObterAsync(id));
        var linha=await db.PreferenciasConta.AsNoTracking().SingleAsync(x=>x.UsuarioId==id); Assert.Equal(criado,linha.DataCriacao); Assert.NotNull(linha.DataAlteracao);
        Assert.Equal(Padrao,await r.ObterAsync(outro)); Assert.False(await db.PreferenciasConta.AnyAsync(x=>x.UsuarioId==outro));
        Assert.True(await r.AtualizarAsync(id,Padrao)); Assert.False(await db.PreferenciasConta.AnyAsync(x=>x.UsuarioId==id)); Assert.Equal(Padrao,await r.ObterAsync(id));
    });
    [Fact]
    public Task ContaInexistenteOuTrocaObrigatoria()=>Executar(async(db,id,outro)=>{
        var r=new PreferenciasUsuarioRepository(db); var ausente=Guid.NewGuid(); Assert.Null(await r.ObterAsync(ausente)); Assert.False(await r.AtualizarAsync(ausente,Padrao));
        await db.Credenciais.Where(c=>c.UsuarioId==id).ExecuteUpdateAsync(s=>s.SetProperty(c=>c.ExigirTrocaSenha,true)); Assert.Null(await r.ObterAsync(id)); Assert.False(await r.AtualizarAsync(id,Padrao with {TemaAplicativo="ESCURO"})); Assert.False(await db.PreferenciasConta.AnyAsync(p=>p.UsuarioId==id));
    });
    [Fact]
    public Task PrimeiraPersonalizacaoConcorrente()=>Executar(async(db,id,outro)=>{
        var a=Padrao with {TemaAplicativo="ESCURO"}; var b=Padrao with {Idioma="es-ES"};
        var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Salvar(PreferenciasUsuarioResponse p) { await using var ctx=Abrir(); await inicio.Task; return await new PreferenciasUsuarioRepository(ctx).AtualizarAsync(id,p); }
        var t1=Salvar(a); var t2=Salvar(b); inicio.SetResult(); var resultados=await Task.WhenAll(t1,t2); Assert.All(resultados,x=>Assert.True(x));
        Assert.Equal(1,await db.PreferenciasConta.CountAsync(p=>p.UsuarioId==id)); var final=await new PreferenciasUsuarioRepository(db).ObterAsync(id); Assert.True(final==a || final==b);
    });
}
