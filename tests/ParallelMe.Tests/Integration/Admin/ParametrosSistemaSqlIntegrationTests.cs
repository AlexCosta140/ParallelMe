using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Admin;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Infrastructure.Data;
using ParallelMe.Infrastructure.Repositories.Admin;

namespace ParallelMe.Tests.Integration.Admin;

[CollectionDefinition("Parametros SQL exclusivos", DisableParallelization = true)]
public sealed class ParametrosSqlCollection { }

[Collection("Parametros SQL exclusivos")]
public sealed class ParametrosSistemaSqlIntegrationTests
{
    private static string ConnectionString => Environment.GetEnvironmentVariable("PARALLELME_TEST_SQL")
        ?? @"Server=Vaio\SQLEXPRESS;Database=ParallelMe_Test;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
    private const string S = "SEGURANCA.SENHAS.";
    private const string Senha = "Exemplo7!abc";
    private static ParallelMeDbContext CriarContexto(string? connectionString = null) =>
        new(new DbContextOptionsBuilder<ParallelMeDbContext>().UseSqlServer(connectionString ?? ConnectionString).Options);
    private static ConfiguracoesSeguranca Config(ParallelMeDbContext db) =>
        new(new ParametroSistemaService(new ParametroSistemaRepository(db)));
    private static async Task Alterar(ParallelMeDbContext db, string chave, string? valor)
    {
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE admin.ParametrosSistema SET Valor = {valor} WHERE Chave = {S + chave}"));
    }
    private static async Task Executar(Func<ParallelMeDbContext, ConfiguracoesSeguranca, VerificadorFake, PoliticaSenhaService, Task> teste)
    {
        await using var db = CriarContexto();
        await db.Database.OpenConnectionAsync();
        Assert.Equal("ParallelMe_Test", db.Database.GetDbConnection().Database);
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var config = Config(db);
            var fake = new VerificadorFake();
            await teste(db, config, fake, new PoliticaSenhaService(fake, config));
        }
        finally { await tx.RollbackAsync(); }
    }
    [Fact]
    public Task LeituraRealDos17Parametros() => Executar(async (db, config, fake, politica) =>
    {
        Assert.Equal(new ConfiguracaoSenha(10,128,true,true,true,true,true,true,3,true), await config.ObterSenhaAsync());
        Assert.Equal(new ConfiguracaoRecuperacao(10,5,3,15,10,15), await config.ObterRecuperacaoAsync());
        Assert.Equal(5, await config.ObterHistoricoAsync());
        await politica.ValidarAsync(Senha);
        Assert.Equal(3, fake.Timeout);
    });
    [Fact]
    public Task MinimoDinamico() => Executar(async (db, config, fake, politica) =>
    {
        await politica.ValidarAsync(Senha);
        await Alterar(db,"COMPRIMENTO_MINIMO","20");
        await Assert.ThrowsAsync<DadosInvalidosException>(() => politica.ValidarAsync(Senha));
        await Alterar(db,"COMPRIMENTO_MINIMO","10");
        await politica.ValidarAsync(Senha);
    });
    [Fact]
    public Task MaximoDinamico() => Executar(async (db, config, fake, politica) =>
    {
        await Alterar(db,"COMPRIMENTO_MAXIMO","10");
        await Assert.ThrowsAsync<DadosInvalidosException>(() => politica.ValidarAsync(Senha));
    });
    [Theory]
    [InlineData("EXIGIR_MAIUSCULA","exemplo7!abc")]
    [InlineData("EXIGIR_MINUSCULA","EXEMPLO7!ABC")]
    [InlineData("EXIGIR_NUMERO","Exemplox!abc")]
    [InlineData("EXIGIR_ESPECIAL","Exemplo77abc")]
    [InlineData("VERIFICAR_COMUNS","Password123!")]
    public Task RegraDesativada(string chave,string senha) => Executar(async (db, config, fake, politica) =>
    {
        await Assert.ThrowsAsync<DadosInvalidosException>(() => politica.ValidarAsync(senha));
        await Alterar(db,chave,"false");
        await politica.ValidarAsync(senha);
    });
    [Fact]
    public Task ModoDinamico() => Executar(async (db, config, fake, politica) =>
    {
        fake.Resultado = ResultadoVerificacaoSenha.Indisponivel;
        await Assert.ThrowsAsync<VerificacaoSenhaIndisponivelException>(() => politica.ValidarAsync(Senha));
        await Alterar(db,"MODO_VERIFICACAO","TOLERANTE");
        await politica.ValidarAsync(Senha);
        fake.Resultado = ResultadoVerificacaoSenha.Comprometida;
        await Assert.ThrowsAsync<DadosInvalidosException>(() => politica.ValidarAsync(Senha));
    });
    [Fact]
    public Task TimeoutDinamico() => Executar(async (db, config, fake, politica) =>
    {
        await Alterar(db,"TIMEOUT_VERIFICACAO_SEGUNDOS","7");
        await politica.ValidarAsync(Senha);
        Assert.Equal(7,fake.Timeout);
    });
    [Fact]
    public Task HibpDesativado() => Executar(async (db, config, fake, politica) =>
    {
        await Alterar(db,"VERIFICAR_COMPROMETIDAS","false");
        fake.Resultado = ResultadoVerificacaoSenha.Comprometida;
        await politica.ValidarAsync(Senha);
        Assert.Equal(0,fake.Timeout);
    });
    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("9")]
    [InlineData("129")]
    public Task ValorInvalido(string? valor) => Executar(async (db, config, fake, politica) =>
    {
        await Alterar(db,"COMPRIMENTO_MINIMO",valor);
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => politica.ValidarAsync(Senha));
        Assert.Equal(0,fake.Timeout);
    });
    [Theory]
    [InlineData("inativo")]
    [InlineData("ausente")]
    [InlineData("tipo")]
    public Task MetadadosInvalidos(string caso) => Executar(async (db, config, fake, politica) =>
    {
        const string chave = S + "COMPRIMENTO_MINIMO";
        var linhas = caso switch
        {
            "inativo" => await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE admin.ParametrosSistema SET Ativo=0 WHERE Chave={chave}"),
            "ausente" => await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE admin.ParametrosSistema SET Chave={chave + ".TESTE_TEMP"} WHERE Chave={chave}"),
            _ => await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE admin.ParametrosSistema SET TipoValor='TEXTO' WHERE Chave={chave}")
        };
        Assert.Equal(1,linhas);
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => politica.ValidarAsync(Senha));
    });
    [Fact]
    public Task LimitesContraditorios() => Executar(async (db, config, fake, politica) =>
    {
        await Alterar(db,"COMPRIMENTO_MINIMO","20");
        await Alterar(db,"COMPRIMENTO_MAXIMO","10");
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => politica.ValidarAsync(Senha));
    });
    [Fact]
    public async Task BancoInacessivel()
    {
        var cs = new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "ParallelMe_Test_Inexistente_" + Guid.NewGuid().ToString("N") };
        await using var db = CriarContexto(cs.ConnectionString);
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => Config(db).ObterSenhaAsync());
    }
    [Fact]
    public async Task RollbackPreservaValor()
    {
        await using var antes = CriarContexto();
        var original = await Config(antes).ObterSenhaAsync();
        await Executar(async (db, config, fake, politica) =>
        {
            await Alterar(db,"TIMEOUT_VERIFICACAO_SEGUNDOS","9");
            Assert.Equal(9,(await config.ObterSenhaAsync()).TimeoutSegundos);
        });
        await using var depois = CriarContexto();
        Assert.Equal(original,await Config(depois).ObterSenhaAsync());
    }
    private sealed class VerificadorFake : IVerificadorSenhaComprometida
    {
        public int Timeout { get; private set; }
        public ResultadoVerificacaoSenha Resultado { get; set; } = ResultadoVerificacaoSenha.NaoEncontrada;
        public Task<ResultadoVerificacaoSenha> VerificarAsync(string senha,int timeoutSegundos,CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Timeout = timeoutSegundos;
            return Task.FromResult(Resultado);
        }
    }
}
