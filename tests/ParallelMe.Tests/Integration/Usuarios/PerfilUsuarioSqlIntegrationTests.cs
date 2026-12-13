using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Services.Usuarios;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Domain.Entities.Usuarios;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;
using ParallelMe.Infrastructure.Repositories.Usuarios;
using ParallelMe.Infrastructure.Security;

namespace ParallelMe.Tests.Integration.Usuarios;

[CollectionDefinition("Perfil SQL exclusivo", DisableParallelization = true)]
public sealed class PerfilSqlCollection { }
[Collection("Perfil SQL exclusivo")]
public sealed class PerfilUsuarioSqlIntegrationTests
{
    private static async Task<Guid> Criar(ParallelMeDbContext db)
    {
        var h = new PasswordHasher().GerarHash("PerfilTeste123!abc");
        var email = $"perfil-{Guid.NewGuid():N}@parallelme.local";
        var u = Usuario.Criar("Nome", "Teste", email, email.ToUpperInvariant(), new DateOnly(1990,1,1), "1.0", DateTime.UtcNow, "1.0", DateTime.UtcNow, h.PasswordHash, h.AlgoritmoHash, h.ParametrosHash);
        u.ConfirmarEmail(); db.Usuarios.Add(u); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); return u.UsuarioId;
    }
    private static async Task Executar(Func<ParallelMeDbContext, Guid, Task> teste)
    {
        await using var db = new ParallelMeDbContext(new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL") ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;", o => o.CommandTimeout(30)).Options);
        await db.Database.OpenConnectionAsync(); Assert.Equal("ParallelMe_Test", db.Database.GetDbConnection().Database);
        await using var tx = await db.Database.BeginTransactionAsync();
        try { await teste(db, await Criar(db)); } finally { await tx.RollbackAsync(); }
    }
    private static PerfilUsuarioService Servico(ParallelMeDbContext db) => new(new UsuarioRepository(db), new ValidacaoDadosPessoais(new ParametroSistemaService(new ParametroSistemaRepository(db))));
    [Fact]
    public Task AtualizaSomentePerfilEIsolaUsuarios() => Executar(async (db,id) =>
    {
        var outro = await Criar(db); var repo = new UsuarioRepository(db); var s = Servico(db);
        var antes = (await repo.ObterPorIdAsync(id))!; var outroAntes = await s.ObterAsync(outro);
        Assert.True(await s.AtualizarAsync(id,new("  Novo  ","  Sobrenome  ",antes.DataNascimento)));
        var depois = (await repo.ObterPorIdAsync(id))!;
        Assert.Equal("Novo",depois.Nome); Assert.Equal("Sobrenome",depois.Sobrenome);
        Assert.Equal(antes.Email,depois.Email); Assert.Equal(antes.EmailNormalizado,depois.EmailNormalizado);
        Assert.Equal(antes.StatusConta,depois.StatusConta); Assert.Equal(antes.EmailConfirmado,depois.EmailConfirmado);
        Assert.Equal(antes.DataAceiteTermos,depois.DataAceiteTermos); Assert.Equal(antes.DataAceitePrivacidade,depois.DataAceitePrivacidade);
        Assert.Equal(antes.FalhasLoginConsecutivas,depois.FalhasLoginConsecutivas); Assert.Equal(antes.BloqueadoAte,depois.BloqueadoAte);
        Assert.Equal(antes.Credencial!.PasswordHash,depois.Credencial!.PasswordHash); Assert.Equal(antes.Credencial.ParametrosHash,depois.Credencial.ParametrosHash);
        Assert.Equal(antes.Credencial.ExigirTrocaSenha,depois.Credencial.ExigirTrocaSenha); Assert.NotNull(depois.DataAlteracao);
        Assert.Equal(outroAntes,await s.ObterAsync(outro));
    });
    [Fact]
    public Task SnapshotDesatualizadoNaoSobrescreve() => Executar(async (db,id) =>
    {
        var repo = new UsuarioRepository(db); var original = (await repo.ObterPerfilAsync(id))!;
        Assert.True(await repo.AtualizarPerfilAsync(original,new("Primeiro","Teste",original.DataNascimento)));
        Assert.False(await repo.AtualizarPerfilAsync(original,new("Segundo","Teste",original.DataNascimento)));
        Assert.Equal("Primeiro",(await repo.ObterPerfilAsync(id))!.Nome);
    });
    [Fact]
    public Task NascimentoInvalidoNaoPersiste() => Executar(async (db,id) =>
    {
        var s = Servico(db); var antes = await s.ObterAsync(id);
        await Assert.ThrowsAsync<DadosInvalidosException>(() => s.AtualizarAsync(id,new("Novo","Teste",DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))));
        Assert.Equal(antes,await s.ObterAsync(id));
    });
    [Fact]
    public Task UsuarioInexistenteNaoAtualiza() => Executar(async (db,id) =>
    {
        var s = Servico(db); var ausente = Guid.NewGuid(); Assert.Null(await s.ObterAsync(ausente));
        Assert.False(await s.AtualizarAsync(ausente,new("Novo","Teste",new DateOnly(1990,1,1))));
    });
    [Fact]
    public Task TrocaObrigatoriaImpedeAtualizacao() => Executar(async (db,id) =>
    {
        var repo = new UsuarioRepository(db); var original = (await repo.ObterPerfilAsync(id))!;
        await db.Credenciais.Where(c=>c.UsuarioId==id).ExecuteUpdateAsync(s=>s.SetProperty(c=>c.ExigirTrocaSenha,true));
        Assert.Null(await repo.ObterPerfilAsync(id));
        Assert.False(await repo.AtualizarPerfilAsync(original,new("Novo","Teste",original.DataNascimento)));
    });
}
