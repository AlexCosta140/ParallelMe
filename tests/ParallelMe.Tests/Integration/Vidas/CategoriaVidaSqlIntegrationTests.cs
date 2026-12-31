using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using ParallelMe.Infrastructure.Repositories.Admin;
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
public sealed class CategoriaVidaSqlIntegrationTests
{
    private static ParallelMeDbContext Abrir(params IInterceptor[] interceptores) => new(new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL") ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;",o=>o.CommandTimeout(30)).AddInterceptors(interceptores).Options);
    private static async Task Executar(Func<ParallelMeDbContext,Guid,Guid,Task> teste)
    {
        await using var db=Abrir(); await db.Database.OpenConnectionAsync(); Assert.Equal("ParallelMe_Test",db.Database.GetDbConnection().Database);
        var ids=new List<Guid>();
        try
        {
            for(int i=0;i<2;i++) { var h=new PasswordHasher().GerarHash("PreferenciaTeste123!abc"); var email=$"pref-{Guid.NewGuid():N}@parallelme.local"; var u=Usuario.Criar("Nome","Teste",email,email.ToUpperInvariant(),new DateOnly(1990,1,1),"1.0",DateTime.UtcNow,"1.0",DateTime.UtcNow,h.PasswordHash,h.AlgoritmoHash,h.ParametrosHash); u.ConfirmarEmail(); ids.Add(u.UsuarioId); db.Usuarios.Add(u); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }
            await teste(db,ids[0],ids[1]);
        }
        finally { db.ChangeTracker.Clear(); await db.CategoriasVida.Where(p=>p.UsuarioId.HasValue && ids.Contains(p.UsuarioId.Value)).ExecuteDeleteAsync(); await db.Credenciais.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); await db.Usuarios.Where(p=>ids.Contains(p.UsuarioId)).ExecuteDeleteAsync(); }
    }
    private sealed class Parametros(int limite) : IParametroSistemaService
    {
        public Task<ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves,CancellationToken ct=default)=>Task.FromResult(new ParametrosSistema(chaves.Select(c=>new ParametroSistemaLeitura(c,"INTEIRO",limite.ToString(System.Globalization.CultureInfo.InvariantCulture),true))));
    }
    private static CategoriaVidaRepository Repo(ParallelMeDbContext db,int limite=100)=>new(db,new Parametros(limite));
    private static Task<ResultadoCategoria> Criar(CategoriaVidaRepository r,Guid u,string nome)=>r.AplicarAsync(u,Guid.Empty,OperacaoCategoria.Criar,new(){Nome=nome});
    private static string Nome()=>"Teste "+Guid.NewGuid().ToString("N");
    [Fact]
    public Task CicloEIsolamento()=>Executar(async(db,id,outro)=>{
        var r=Repo(db); var lista=await r.ListarAsync(id,false); Assert.NotNull(lista); Assert.Equal(7,lista.Count(x=>x.EhSistema));
        var global=lista.First(x=>x.EhSistema); Assert.Equal(StatusOperacaoCategoria.NaoEncontrado,(await r.AplicarAsync(id,global.CategoriaVidaId,OperacaoCategoria.Desativar,null)).Status);
        var nome=Nome(); var a=await Criar(r,id,nome); Assert.Equal(StatusOperacaoCategoria.Sucesso,a.Status); var k=a.Id!.Value;
        Assert.Null(await r.ObterAsync(outro,k)); Assert.Equal(StatusOperacaoCategoria.NaoEncontrado,(await r.AplicarAsync(outro,k,OperacaoCategoria.Editar,new(){Nome=Nome()})).Status);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await Criar(r,outro,nome)).Status);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await r.AplicarAsync(id,k,OperacaoCategoria.Editar,new(){Nome=nome,Cor="#ABCDEF"})).Status);
        Assert.Equal("#ABCDEF",(await r.ObterAsync(id,k))!.Cor);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await r.AplicarAsync(id,k,OperacaoCategoria.Desativar,null)).Status);
        var inativa=(await r.ObterAsync(id,k))!; Assert.False(inativa.Ativa); Assert.DoesNotContain((await r.ListarAsync(id,false))!,x=>x.CategoriaVidaId==k); Assert.Contains((await r.ListarAsync(id,true))!,x=>x.CategoriaVidaId==k);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await r.AplicarAsync(id,k,OperacaoCategoria.Desativar,null)).Status); Assert.Equal(inativa.DataAlteracao,(await r.ObterAsync(id,k))!.DataAlteracao);
        Assert.Equal(StatusOperacaoCategoria.ConflitoNome,(await Criar(r,id,nome)).Status);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await r.AplicarAsync(id,k,OperacaoCategoria.Reativar,null)).Status); var ativa=(await r.ObterAsync(id,k))!; Assert.True(ativa.Ativa);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await r.AplicarAsync(id,k,OperacaoCategoria.Reativar,null)).Status); Assert.Equal(ativa.DataAlteracao,(await r.ObterAsync(id,k))!.DataAlteracao);
    });
    [Fact]
    public Task DuplicidadeCollation()=>Executar(async(db,id,outro)=>{
        var r=Repo(db); Assert.Equal(StatusOperacaoCategoria.ConflitoNome,(await Criar(r,id,"FAMILIA")).Status);
        var nome=Nome(); Assert.Equal(StatusOperacaoCategoria.Sucesso,(await Criar(r,id,nome+" Á")).Status); Assert.Equal(StatusOperacaoCategoria.ConflitoNome,(await Criar(r,id,nome.ToUpperInvariant()+" a")).Status);
    });
    [Fact]
    public Task LimiteEReativacao()=>Executar(async(db,id,outro)=>{
        var r=Repo(db,1); var a=await Criar(r,id,Nome()); Assert.Equal(StatusOperacaoCategoria.Sucesso,a.Status); var k=a.Id!.Value;
        Assert.Equal(StatusOperacaoCategoria.LimiteAtingido,(await Criar(r,id,Nome())).Status);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await r.AplicarAsync(id,k,OperacaoCategoria.Desativar,null)).Status);
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await Criar(r,id,Nome())).Status);
        Assert.Equal(StatusOperacaoCategoria.LimiteAtingido,(await r.AplicarAsync(id,k,OperacaoCategoria.Reativar,null)).Status);
        Assert.Equal(1,await db.CategoriasVida.CountAsync(x=>x.UsuarioId==id && x.Ativa));
    });
    [Fact]
    public Task ParametroInvalido()=>Executar(async(db,id,outro)=>{
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(()=>Criar(Repo(db,0),id,Nome())); Assert.False(await db.CategoriasVida.AnyAsync(x=>x.UsuarioId==id));
    });
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Concorrencia(bool mesmoNome)=>Executar(async(db,id,outro)=>{
        var nome=Nome(); var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<ResultadoCategoria> Salvar(string n){await using var ctx=Abrir(); await inicio.Task; return await Criar(Repo(ctx,mesmoNome?100:1),id,n);}
        var a=Salvar(nome); var b=Salvar(mesmoNome?nome:Nome()); inicio.SetResult(); var resultados=await Task.WhenAll(a,b);
        Assert.Single(resultados,x=>x.Status==StatusOperacaoCategoria.Sucesso); Assert.Single(resultados,x=>x.Status==(mesmoNome?StatusOperacaoCategoria.ConflitoNome:StatusOperacaoCategoria.LimiteAtingido)); Assert.Equal(1,await db.CategoriasVida.CountAsync(x=>x.UsuarioId==id));
    });

    private sealed class RetornoAtualizacao(int quantidade) : DbCommandInterceptor
    {
        public int Ocorrencias { get; private set; }
        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) && command.CommandText.Contains("[vidas].[CategoriasVida]", StringComparison.OrdinalIgnoreCase))
            {
                Ocorrencias++;
                Assert.Equal(1, result);
                return ValueTask.FromResult(quantidade);
            }
            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public Task RevisaoPersistenciaRegistrosAfetados(int quantidade) => Executar(async (db, id, outro) =>
    {
        var nome = Nome();
        var criado = await Criar(Repo(db), id, nome);
        Assert.Equal(StatusOperacaoCategoria.Sucesso, criado.Status);
        var k = criado.Id!.Value;
        var novo = Nome();
        var interceptor = new RetornoAtualizacao(quantidade);
        await using (var ctx = Abrir(interceptor))
        {
            var r = Repo(ctx);
            if (quantidade == 2)
                await Assert.ThrowsAsync<InvalidOperationException>(() => r.AplicarAsync(id, k, OperacaoCategoria.Editar, new() { Nome = novo }));
            else
            {
                var resultado = await r.AplicarAsync(id, k, OperacaoCategoria.Editar, new() { Nome = novo });
                Assert.Equal(quantidade == 0 ? StatusOperacaoCategoria.NaoEncontrado : StatusOperacaoCategoria.Sucesso, resultado.Status);
            }
            Assert.Equal(1, interceptor.Ocorrencias);
        }
        Assert.Equal(quantidade == 1 ? novo : nome, (await Repo(db).ObterAsync(id, k))!.Nome);
    });
    private sealed class FalhaParametros(int modo) : DbCommandInterceptor
    {
        public int Ocorrencias { get; private set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[admin].[ParametrosSistema]", StringComparison.OrdinalIgnoreCase))
            {
                Ocorrencias++;
                if (modo == 0) throw new TimeoutException("Timeout controlado");
                if (modo == 1) throw new InvalidOperationException("Timeout interno", new TimeoutException());
                throw new OperationCanceledException(cancellationToken);
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RevisaoPersistenciaTimeoutParametros(int modo)
    {
        var falha = new FalhaParametros(modo);
        await using var db = Abrir(falha);
        await db.Database.OpenConnectionAsync();
        Assert.Equal("ParallelMe_Test", db.Database.GetDbConnection().Database);
        var repo = new ParametroSistemaRepository(db);
        if (modo == 2)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repo.ObterAsync(new[] { "VIDAS.CATEGORIAS.LIMITE_PERSONALIZADAS" }));
        else
        {
            var ex = await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => repo.ObterAsync(new[] { "VIDAS.CATEGORIAS.LIMITE_PERSONALIZADAS" }));
            // O EF Core pode encapsular o timeout em InvalidOperationException.
            var causa = ex.InnerException;
            if (modo == 1 || causa is InvalidOperationException)
                causa = Assert.IsType<InvalidOperationException>(causa).InnerException;
            Assert.IsType<TimeoutException>(causa);
        }
        Assert.Equal(1, falha.Ocorrencias);
    }
    private sealed class PerdaElegibilidade(Guid usuarioId, bool antes) : DbCommandInterceptor
    {
        public int Ocorrencias { get; private set; }
        private async Task Alterar(CancellationToken ct)
        {
            if (Ocorrencias != 0) return;
            Ocorrencias++;
            await using var outro = Abrir();
            Assert.Equal(1, await outro.Usuarios.Where(u => u.UsuarioId == usuarioId).ExecuteUpdateAsync(x => x.SetProperty(u => u.BloqueadoAte, (DateTime?)DateTime.UtcNow.AddHours(1)), ct));
        }
        private bool consultaCategoria;
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[vidas].[CategoriasVida]", StringComparison.OrdinalIgnoreCase))
            {
                consultaCategoria = true;
                if (antes) await Alterar(cancellationToken);
            }
            else if (!antes && consultaCategoria) await Alterar(cancellationToken);
            return result;
        }
    }
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task RevisaoSegurancaElegibilidade(bool individual, bool antes) => Executar(async (db, id, outro) =>
    {
        var criado = await Criar(Repo(db), id, Nome());
        Assert.Equal(StatusOperacaoCategoria.Sucesso, criado.Status);
        var interceptor = new PerdaElegibilidade(id, antes);
        await using var ctx = Abrir(interceptor);
        var r = Repo(ctx);
        if (individual) Assert.Null(await r.ObterAsync(id, criado.Id!.Value));
        else Assert.Null(await r.ListarAsync(id, true));
        Assert.Equal(1, interceptor.Ocorrencias);
    });

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public Task RevisaoTransacionalProtecoes(int modo) => Executar(async(db,id,outro)=>
    {
        var nome = Nome();
        async Task Operar() { await Criar(Repo(db),id,nome); }
        async Task Rejeitar()
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(Operar);
            Assert.Equal("Operação requer transação própria e contexto sem alterações pendentes.", ex.Message);
        }
        if (modo == 0)
        {
            var pendente = new ParallelMe.Domain.Entities.Vidas.CategoriaVida { CategoriaVidaId = Guid.NewGuid(), UsuarioId = id, Nome = "Pendente", Ativa = true, DataCriacao = DateTime.UtcNow };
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
        Assert.False(await db.CategoriasVida.AnyAsync(x=>x.UsuarioId==id));
    });
    private sealed class FalhaCategoriaAposSalvar : SaveChangesInterceptor
    {
        public Guid CategoriaId;
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,int result,CancellationToken cancellationToken=default)
        {
            CategoriaId = eventData.Context!.ChangeTracker.Entries<ParallelMe.Domain.Entities.Vidas.CategoriaVida>().Single().Entity.CategoriaVidaId;
            throw new InvalidOperationException("Falha controlada de categoria");
        }
    }
    [Fact] public Task RevisaoTransacionalRollbackCategoria() => Executar(async(db,id,outro)=>
    {
        var falha = new FalhaCategoriaAposSalvar();
        var nome = Nome();
        await using(var ctx = Abrir(falha))
        {
            await ctx.Database.OpenConnectionAsync();
            Assert.Equal("ParallelMe_Test",ctx.Database.GetDbConnection().Database);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(()=>Criar(Repo(ctx),id,nome));
            Assert.Equal("Falha controlada de categoria",ex.Message);
            Assert.False(ctx.ChangeTracker.HasChanges());
            Assert.Null(ctx.Database.CurrentTransaction);
        }
        Assert.NotEqual(Guid.Empty,falha.CategoriaId);
        Assert.False(await db.CategoriasVida.AnyAsync(x=>x.CategoriaVidaId==falha.CategoriaId));
        Assert.Equal(StatusOperacaoCategoria.Sucesso,(await Criar(Repo(db),id,nome)).Status);
    });
}
