using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Usuarios;

namespace ParallelMe.Tests.Usuarios;

public class ValidacaoDadosPessoaisTests
{
    private sealed class ParametrosFake(string valor, bool ativo = true) : IParametroSistemaService
    {
        public int Consultas { get; private set; }
        public Task<ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves,
            CancellationToken cancellationToken = default)
        {
            Consultas++;
            return Task.FromResult(new ParametrosSistema([
                new ParametroSistemaLeitura(ValidacaoDadosPessoais.ChaveIdadeMinima, "INTEIRO", valor, ativo)]));
        }
    }
    private static DateOnly Hoje => DateOnly.FromDateTime(DateTime.UtcNow);

    [Theory]
    [InlineData(18)]
    [InlineData(21)]
    public async Task AniversarioNaIdadeMinima_Permitido(int idade)
    {
        await new ValidacaoDadosPessoais(new ParametrosFake(idade.ToString()))
            .ValidarAsync("João", "Silva", Hoje.AddYears(-idade));
    }
    [Fact]
    public async Task AbaixoDaIdadeMinima_Recusado()
    {
        await Assert.ThrowsAsync<DadosInvalidosException>(() =>
            new ValidacaoDadosPessoais(new ParametrosFake("18"))
                .ValidarAsync("João", "Silva", Hoje.AddYears(-18).AddDays(1)));
    }
    [Fact]
    public async Task DataMantida_NaoReaplicaIdade()
    {
        var fake = new ParametrosFake("25");
        var nascimento = Hoje.AddYears(-19);
        await new ValidacaoDadosPessoais(fake).ValidarAsync("João", "Silva", nascimento, nascimento);
        Assert.Equal(0, fake.Consultas);
    }
    [Fact]
    public async Task DataAlterada_RespeitaIdadeVigente()
    {
        await Assert.ThrowsAsync<DadosInvalidosException>(() =>
            new ValidacaoDadosPessoais(new ParametrosFake("25"))
                .ValidarAsync("João", "Silva", Hoje.AddYears(-20), Hoje.AddYears(-19)));
    }
    [Theory]
    [InlineData("17", true)]
    [InlineData("121", true)]
    [InlineData("abc", true)]
    [InlineData("18", false)]
    public async Task ConfiguracaoInvalida_Bloqueia(string valor, bool ativo)
    {
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() =>
            new ValidacaoDadosPessoais(new ParametrosFake(valor, ativo))
                .ValidarAsync("João", "Silva", Hoje.AddYears(-30)));
    }
    [Fact]
    public async Task DataFutura_Recusada()
    {
        await Assert.ThrowsAsync<DadosInvalidosException>(() =>
            new ValidacaoDadosPessoais(new ParametrosFake("18"))
                .ValidarAsync("João", "Silva", Hoje.AddDays(1)));
    }
    [Theory]
    [InlineData("", "Silva")]
    [InlineData("João", " ")]
    public async Task NomeInvalido_Recusado(string nome, string sobrenome)
    {
        await Assert.ThrowsAsync<DadosInvalidosException>(() =>
            new ValidacaoDadosPessoais(new ParametrosFake("18"))
                .ValidarAsync(nome, sobrenome, Hoje.AddYears(-30)));
    }
}
