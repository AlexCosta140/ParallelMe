using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using ParallelMe.Infrastructure.Repositories.Seguranca;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Seguranca;

[CollectionDefinition("Historico SQL exclusivo", DisableParallelization = true)]
public sealed class HistoricoSqlCollection { }

[Collection("Historico SQL exclusivo")]
public sealed class HistoricoSenhaSqlIntegrationTests
{
    private const string Atual = "ExemploAtual7!abc";
    private const string Nova = "ExemploNova8!abc";
    private const string Outra = "ExemploOutra9!abc";
    private static readonly PasswordHasher Hash = new();
    private static ParallelMeDbContext Contexto() => new(new DbContextOptionsBuilder<ParallelMeDbContext>()
        .UseSqlServer(Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL") ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;", o => o.CommandTimeout(30)).Options);
    private static async Task Abrir(ParallelMeDbContext db)
    {
        await db.Database.OpenConnectionAsync();
        Assert.Equal("ParallelMe_Test", db.Database.GetDbConnection().Database);
    }
    private static HistoricoSenhaService Servico(ParallelMeDbContext db)
    {
        var config = new ConfiguracoesSeguranca(new ParametroSistemaService(new ParametroSistemaRepository(db)));
        return new(new HistoricoSenhaRepository(db), Hash, new PoliticaSenhaService(new VerificadorFake(), config), config);
    }
    private sealed class VerificadorFake : IVerificadorSenhaComprometida
    {
        public Task<ResultadoVerificacaoSenha> VerificarAsync(string senha, int timeoutSegundos, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(ResultadoVerificacaoSenha.NaoEncontrada); }
    }
    private static async Task<Guid> Criar(ParallelMeDbContext db)
    {
        var h = Hash.GerarHash(Atual); var email = $"historico-{Guid.NewGuid():N}@parallelme.local";
        var u = Usuario.Criar("Usuario", "Teste", email, email.ToUpperInvariant(), new DateOnly(1990,1,1), "1.0", DateTime.UtcNow, "1.0", DateTime.UtcNow, h.PasswordHash, h.AlgoritmoHash, h.ParametrosHash);
        u.ConfirmarEmail(); db.Usuarios.Add(u); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); return u.UsuarioId;
    }
    private static async Task Limite(ParallelMeDbContext db, int n)
    {
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE admin.ParametrosSistema SET Valor = {n.ToString(System.Globalization.CultureInfo.InvariantCulture)} WHERE Chave = 'SEGURANCA.SENHAS.HISTORICO_QUANTIDADE'"));
    }
    private static async Task EmTransacao(Func<ParallelMeDbContext,Guid,Task> teste)
    {
        await using var db = Contexto(); await Abrir(db);
        await using var tx = await db.Database.BeginTransactionAsync();
        try { await Limite(db,5); await teste(db,await Criar(db)); }
        finally { await tx.RollbackAsync(); }
    }
    private static Task<HistoricoSenhaDados?> Ler(ParallelMeDbContext db, Guid id) => new HistoricoSenhaRepository(db).ObterAsync(id,24);
    private static async Task<long> Inserir(ParallelMeDbContext db, Guid id, PasswordHashResult h, DateTime data)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO usuarios.HistoricoSenhas (UsuarioId,PasswordHash,AlgoritmoHash,ParametrosHash,DataRegistro) VALUES ({id},{h.PasswordHash},{h.AlgoritmoHash},{h.ParametrosHash},{data})");
        return await db.HistoricoSenhas.Where(x=>x.UsuarioId==id).MaxAsync(x=>x.HistoricoSenhaId);
    }
    [Fact]
    public Task PersisteCredencialEMetadados() => EmTransacao(async (db,id) =>
    {
        var antes = (await Ler(db,id))!; var s = Servico(db); var a = await s.PrepararAsync(id,Nova);
        Assert.Empty((await Ler(db,id))!.Anteriores);
        await s.AplicarAsync(a); var depois = (await Ler(db,id))!;
        Assert.True(Hash.VerificarSenha(Nova,depois.Credencial.Hash,depois.Credencial.Algoritmo,depois.Credencial.Parametros));
        var h = Assert.Single(depois.Anteriores); Assert.Equal(antes.Credencial.Hash,h.Hash); Assert.Equal(antes.Credencial.Algoritmo,h.Algoritmo); Assert.Equal(antes.Credencial.Parametros,h.Parametros);
        Assert.NotNull(depois.Credencial.Alteracao); Assert.False(depois.Credencial.ExigirTroca);
        Assert.True(depois.Credencial.UltimaAlteracao >= antes.Credencial.UltimaAlteracao);
    });
    [Theory][InlineData(false)][InlineData(true)]
    public Task RejeitaReutilizacaoReal(bool anterior) => EmTransacao(async (db,id) =>
    {
        var s=Servico(db); if(anterior) await s.AplicarAsync(await s.PrepararAsync(id,Nova));
        await Assert.ThrowsAsync<DadosInvalidosException>(()=>s.PrepararAsync(id,Atual));
    });
    [Theory][InlineData(5,5)][InlineData(24,24)][InlineData(24,5)]
    public Task LimitaHistorico(int inicial,int final) => EmTransacao(async (db,id) =>
    {
        await Limite(db,inicial); var h=Hash.GerarHash(Outra); var ids=new List<long>(); var data=new DateTime(2020,1,1);
        for(int i=0;i<inicial;i++) ids.Add(await Inserir(db,id,h,data));
        await Limite(db,final); var s=Servico(db); var a=await s.PrepararAsync(id,Nova); Assert.Equal(final,a.Limite); await s.AplicarAsync(a);
        var depois=(await Ler(db,id))!; Assert.Equal(final,await db.HistoricoSenhas.CountAsync(x=>x.UsuarioId==id));
        Assert.Equal(ids.AsEnumerable().Reverse().Take(final-1).ToArray(),depois.Anteriores.Skip(1).Select(x=>x.Id).ToArray());
        Assert.Equal(a.Original.Credencial.Hash,depois.Anteriores[0].Hash);
    });
    [Theory][InlineData("Argon2id","hash-invalido")][InlineData("PBKDF2-HMAC-SHA256","hash-invalido")]
    public Task BloqueiaHistoricoInvalido(string algoritmo,string hash) => EmTransacao(async(db,id)=>
    {
        await Inserir(db,id,new(hash,algoritmo,"{}"),DateTime.UtcNow);
        await Assert.ThrowsAsync<HistoricoSenhaIndisponivelException>(()=>Servico(db).PrepararAsync(id,Nova));
    });
    [Fact]
    public Task DetectaHistoricoAlterado() => EmTransacao(async(db,id)=>
    {
        var s=Servico(db); var a=await s.PrepararAsync(id,Nova); await Inserir(db,id,Hash.GerarHash(Outra),DateTime.UtcNow);
        await Assert.ThrowsAsync<AlteracaoSenhaConcorrenteException>(()=>s.AplicarAsync(a));
        Assert.Equal(a.Original.Credencial,(await Ler(db,id))!.Credencial);
    });
    [Fact]
    public Task IsolaUsuarios() => EmTransacao(async(db,id)=>
    {
        var outro=await Criar(db); var antes=(await Ler(db,outro))!; var s=Servico(db); await s.AplicarAsync(await s.PrepararAsync(id,Nova));
        var depois=(await Ler(db,outro))!; Assert.Equal(antes.Credencial,depois.Credencial); Assert.Empty(depois.Anteriores);
    });
    [Fact]
    public Task Cancelamento() => EmTransacao(async(db,id)=>
    {
        var s=Servico(db); var a=await s.PrepararAsync(id,Nova);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>s.AplicarAsync(a,new CancellationToken(true)));
        Assert.Equal(a.Original.Credencial,(await Ler(db,id))!.Credencial); Assert.Empty((await Ler(db,id))!.Anteriores);
    });
    private static async Task ComUsuarioPersistido(Func<Guid,Task> teste)
    {
        await using var db=Contexto(); await Abrir(db); var id=await Criar(db);
        try { await teste(id); }
        finally
        {
            await using var limpeza=Contexto(); await Abrir(limpeza); await using var tx=await limpeza.Database.BeginTransactionAsync();
            await limpeza.HistoricoSenhas.Where(x=>x.UsuarioId==id).ExecuteDeleteAsync();
            await limpeza.Credenciais.Where(x=>x.UsuarioId==id).ExecuteDeleteAsync();
            await limpeza.Usuarios.Where(x=>x.UsuarioId==id).ExecuteDeleteAsync(); await tx.CommitAsync();
        }
    }
    [Fact]
    public Task RollbackExterno() => ComUsuarioPersistido(async id=>
    {
        await using var db=Contexto(); await Abrir(db); var s=Servico(db); var a=await s.PrepararAsync(id,Nova);
        await using(var tx=await db.Database.BeginTransactionAsync())
        { await s.AplicarAsync(a); Assert.Single((await Ler(db,id))!.Anteriores); Assert.Same(tx,db.Database.CurrentTransaction); await tx.RollbackAsync(); }
        await using var leitura=Contexto(); await Abrir(leitura); var depois=(await Ler(leitura,id))!;
        Assert.Equal(a.Original.Credencial,depois.Credencial); Assert.Empty(depois.Anteriores);
    });
    [Fact]
    public Task FalhaNaGravacaoReverteInsercao() => ComUsuarioPersistido(async id=>
    {
        await using var db=Contexto(); await Abrir(db); var s=Servico(db); var a=await s.PrepararAsync(id,Nova);
        // Algoritmo estruturalmente válido para a entidade, mas proibido pelo CHECK SQL.
        var invalida=a with { NovoHash=a.NovoHash with { AlgoritmoHash="INVALIDO" } };
        await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(()=>s.AplicarAsync(invalida));
        await using var leitura=Contexto(); await Abrir(leitura); var depois=(await Ler(leitura,id))!;
        Assert.Equal(a.Original.Credencial,depois.Credencial); Assert.Empty(depois.Anteriores);
    });
    [Fact]
    public Task ConcorrenciaReal() => ComUsuarioPersistido(async id=>
    {
        await using var dbA=Contexto(); await using var dbB=Contexto(); await Abrir(dbA); await Abrir(dbB);
        var sA=Servico(dbA); var sB=Servico(dbB); var a=await sA.PrepararAsync(id,Nova); var b=await sB.PrepararAsync(id,Outra);
        var inicio=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Aplicar(HistoricoSenhaService s,AlteracaoSenhaPreparada p)
        { await inicio.Task; try { await s.AplicarAsync(p); return true; } catch(AlteracaoSenhaConcorrenteException) { return false; } }
        var tA=Aplicar(sA,a); var tB=Aplicar(sB,b); inicio.SetResult(true); var resultados=await Task.WhenAll(tA,tB);
        Assert.Single(resultados, x=>x); await using var leitura=Contexto(); await Abrir(leitura); var depois=(await Ler(leitura,id))!;
        Assert.Equal(resultados[0]?a.NovoHash.PasswordHash:b.NovoHash.PasswordHash,depois.Credencial.Hash);
        Assert.Equal(a.Original.Credencial.Hash,Assert.Single(depois.Anteriores).Hash);
    });
}
