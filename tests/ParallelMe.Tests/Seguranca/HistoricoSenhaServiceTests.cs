using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.DTOs.Seguranca;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Seguranca;
namespace ParallelMe.Tests.Seguranca;
public class HistoricoSenhaServiceTests
{
    private static readonly Guid Id = Guid.NewGuid();
    [Fact]
    public async Task PreparaEAplicaSemEnviarSenhaAoRepositorio()
    {
        var repo = new Repo(); var hash = new Hash();
        var s = Criar(repo, hash);
        var a = await s.PrepararAsync(Id, "nova");
        Assert.Equal(5, a.Limite); Assert.Equal(2, hash.Verificacoes); Assert.Equal(1, hash.Geracoes);
        Assert.Equal(0, repo.Aplicacoes); Assert.Equal("novo-hash", a.NovoHash.PasswordHash);
        await s.AplicarAsync(a); Assert.Equal(1, repo.Aplicacoes);
    }
    [Theory]
    [InlineData("atual")][InlineData("anterior")]
    public async Task RejeitaReutilizacao(string senha)
    {
        var repo = new Repo(); var hash = new Hash();
        await Assert.ThrowsAsync<DadosInvalidosException>(() => Criar(repo, hash).PrepararAsync(Id, senha));
        Assert.Equal(0, hash.Geracoes); Assert.Equal(0, repo.Aplicacoes);
    }
    [Theory]
    [InlineData(ResultadoVerificacaoHash.AlgoritmoNaoSuportado)]
    [InlineData(ResultadoVerificacaoHash.DadosHashInvalidos)]
    [InlineData((ResultadoVerificacaoHash)0)]
    public async Task FalhaFechada(ResultadoVerificacaoHash resultado)
    {
        var hash = new Hash { Falha = resultado }; var repo = new Repo();
        await Assert.ThrowsAsync<HistoricoSenhaIndisponivelException>(() => Criar(repo, hash).PrepararAsync(Id, "nova"));
        Assert.Equal(0, hash.Geracoes); Assert.Equal(0, repo.Aplicacoes);
    }
    [Fact]
    public async Task CredencialAusente()
    {
        var repo = new Repo { Ausente = true }; var hash = new Hash();
        await Assert.ThrowsAsync<HistoricoSenhaIndisponivelException>(() => Criar(repo, hash).PrepararAsync(Id, "nova"));
        Assert.Equal(0, hash.Geracoes);
    }
    [Theory][InlineData(5)][InlineData(24)]
    public async Task LimiteConfigurado(int limite)
    {
        var repo = new Repo(); var a = await Criar(repo, new Hash(), limite).PrepararAsync(Id, "nova");
        Assert.Equal(limite, repo.Limite); Assert.Equal(limite, a.Limite);
    }
    [Fact]
    public async Task Cancelamento()
    {
        var repo = new Repo(); var hash = new Hash();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar(repo, hash).PrepararAsync(Id, "nova", new CancellationToken(true)));
        Assert.Equal(0, repo.Limite); Assert.Equal(0, hash.Geracoes);
    }
    private static HistoricoSenhaService Criar(Repo repo, Hash hash, int limite = 5) => new(repo, hash, new Politica(), new ConfiguracoesSeguranca(new Parametros(limite)));
    private sealed class Politica : IPoliticaSenhaService
    {
        public Task ValidarAsync(string? senha, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    private sealed class Parametros(int limite) : IParametroSistemaService
    {
        public Task<ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ParametrosSistema(chaves.Select(c => new ParametroSistemaLeitura(c, "INTEIRO", limite.ToString(System.Globalization.CultureInfo.InvariantCulture), true))));
    }
    private sealed class Repo : IHistoricoSenhaRepository
    {
        public bool Ausente; public int Limite; public int Aplicacoes;
        public Task<HistoricoSenhaDados?> ObterAsync(Guid usuarioId, int limite, CancellationToken ct = default)
        {
            Limite = limite;
            return Task.FromResult<HistoricoSenhaDados?>(Ausente ? null : new(usuarioId, new("atual", "fake", null, DateTime.UnixEpoch, null, false), [new(1,"anterior","fake",null,DateTime.UnixEpoch)]));
        }
        public Task AplicarAsync(AlteracaoSenhaPreparada alteracao, CancellationToken ct = default) { Aplicacoes++; return Task.CompletedTask; }
    }
    private sealed class Hash : IPasswordHasher
    {
        public int Verificacoes; public int Geracoes; public ResultadoVerificacaoHash? Falha;
        public PasswordHashResult GerarHash(string senha) { Geracoes++; return new("novo-hash","fake","{}"); }
        public bool VerificarSenha(string senha,string passwordHash,string algoritmoHash,string? parametrosHash) => senha == passwordHash;
        public ResultadoVerificacaoHash VerificarSenhaDetalhada(string senha,string passwordHash,string algoritmoHash,string? parametrosHash)
        { Verificacoes++; return Falha ?? (senha == passwordHash ? ResultadoVerificacaoHash.SenhaCorrespondente : ResultadoVerificacaoHash.SenhaDiferente); }
    }
}
