using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Admin;

namespace ParallelMe.Tests.Admin;

public sealed class ParametroSistemaServiceTests
{
    [Fact]
    public async Task CarregaEmUmaConsultaEConverteSeisTipos()
    {
        var repo = new Fake([
            new("I", "INTEIRO", "10", true), new("D", "DECIMAL", "19.90", true),
            new("B", "BOOLEANO", "true", true), new("T", "TEXTO", "RIGOROSO", true),
            new("A", "DATA", "2026-12-31", true), new("J", "JSON", "{\"x\":1}", true)]);
        var p = await new ParametroSistemaService(repo).ObterObrigatoriosAsync(["I","D","B","T","A","J","I"]);
        Assert.Equal(1, repo.Consultas);
        Assert.Equal(new[] {"A","B","D","I","J","T"}, repo.Chaves.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(10, p.ObterInteiro("I"));
        Assert.Equal(19.90m, p.ObterDecimal("D"));
        Assert.True(p.ObterBooleano("B"));
        Assert.Equal("RIGOROSO", p.ObterTexto("T"));
        Assert.Equal(new DateOnly(2026,12,31), p.ObterData("A"));
        Assert.Equal(1, p.ObterJson("J").GetProperty("x").GetInt32());
    }
    [Theory]
    [InlineData(false, "10")]
    [InlineData(true, null)]
    public async Task RejeitaInativoOuNulo(bool ativo, string? valor)
    {
        var service = new ParametroSistemaService(new Fake([new("I", "INTEIRO", valor, ativo)]));
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => service.ObterObrigatoriosAsync(["I"]));
    }
    [Fact]
    public async Task RejeitaAusente()
    {
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => new ParametroSistemaService(new Fake([])).ObterObrigatoriosAsync(["I"]));
    }
    [Theory]
    [InlineData("INTEIRO", "abc")]
    [InlineData("INTEIRO", "2147483648")]
    [InlineData("TEXTO", "10")]
    public void RejeitaInteiroInvalido(string tipo, string valor)
    {
        var p = new ParametrosSistema([new("I", tipo, valor, true)]);
        Assert.Throws<ParametroSistemaIndisponivelException>(() => p.ObterInteiro("I"));
    }
    [Fact]
    public async Task RespeitaCancelamento()
    {
        var repo = new Fake([]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ParametroSistemaService(repo).ObterObrigatoriosAsync(["I"], new CancellationToken(true)));
        Assert.Equal(0, repo.Consultas);
    }
    private sealed class Fake(IReadOnlyList<ParametroSistemaLeitura> dados) : IParametroSistemaRepository
    {
        public int Consultas { get; private set; }
        public string[] Chaves = [];
        public CancellationToken Token;
        public CancellationTokenSource? Cancelar;
        public Task<IReadOnlyList<ParametroSistemaLeitura>> ObterAsync(IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default)
        {
            Consultas++;
            Chaves = chaves.ToArray();
            Token = cancellationToken;
            Cancelar?.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(dados);
        }
    }

    [Theory]
    [InlineData("DECIMAL", "abc", 0)]
    [InlineData("DECIMAL", "19,90", 0)]
    [InlineData("BOOLEANO", "1", 1)]
    [InlineData("BOOLEANO", "True", 1)]
    [InlineData("DATA", "2026-02-30", 2)]
    [InlineData("DATA", "31/12/2026", 2)]
    [InlineData("JSON", "{", 3)]
    [InlineData("TEXTO", "19.90", 0)]
    public void RevisaoCoberturaConversao(string tipo, string valor, int leitor)
    {
        var p = new ParametrosSistema([new("K", tipo, valor, true)]);
        Assert.Throws<ParametroSistemaIndisponivelException>(() =>
        {
            switch (leitor)
            {
                case 0: p.ObterDecimal("K"); break;
                case 1: p.ObterBooleano("K"); break;
                case 2: p.ObterData("K"); break;
                case 3: p.ObterJson("K"); break;
            }
        });
    }
    [Fact]
    public async Task RevisaoCoberturaDuplicidade()
    {
        var r = new Fake([new("K", "INTEIRO", "1", true), new("K", "INTEIRO", "2", true)]);
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => new ParametroSistemaService(r).ObterObrigatoriosAsync(["K"]));
        Assert.Equal(1, r.Consultas);
    }
    [Fact]
    public async Task RevisaoCoberturaSemChaves()
    {
        var r = new Fake([]);
        var p = await new ParametroSistemaService(r).ObterObrigatoriosAsync([]);
        Assert.NotNull(p);
        Assert.Equal(0, r.Consultas);
        Assert.Throws<ParametroSistemaIndisponivelException>(() => p.ValidarObrigatorio("K"));
    }
    [Fact]
    public async Task RevisaoCoberturaChavesNulas()
    {
        var r = new Fake([]);
        await Assert.ThrowsAsync<ArgumentNullException>(() => new ParametroSistemaService(r).ObterObrigatoriosAsync(null!));
        Assert.Equal(0, r.Consultas);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RevisaoCoberturaChaveInvalida(int caso)
    {
        var r = new Fake([]);
        var chave = caso == 0 ? "" : caso == 1 ? "  " : new string('K', 151);
        await Assert.ThrowsAsync<ArgumentException>(() => new ParametroSistemaService(r).ObterObrigatoriosAsync([chave]));
        Assert.Equal(0, r.Consultas);
    }
    [Fact]
    public async Task RevisaoCoberturaCancelamentoConsulta()
    {
        using var fonte = new CancellationTokenSource();
        var r = new Fake([]) { Cancelar = fonte };
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ParametroSistemaService(r).ObterObrigatoriosAsync(["K"], fonte.Token));
        Assert.Equal(1, r.Consultas);
        Assert.Equal(fonte.Token, r.Token);
        Assert.Equal(fonte.Token, ex.CancellationToken);
    }

}
