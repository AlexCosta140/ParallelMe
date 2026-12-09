using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Application.Services.Seguranca;
using ParallelMe.Application.Exceptions;
namespace ParallelMe.Tests.Seguranca;
public class PoliticaSenhaServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Ab1!")]
    [InlineData("abcdefgh1!")]
    [InlineData("ABCDEFGH1!")]
    [InlineData("Abcdefghij!")]
    [InlineData("Abcdefghi1")]
    [InlineData("Password123!")]
    public async Task RejeitaSenhaInvalida(string? senha)
    {
        var fake = new Fake(ResultadoVerificacaoSenha.NaoEncontrada);
        await Assert.ThrowsAsync<DadosInvalidosException>(() => new PoliticaSenhaService(fake, new ParametrosSegurancaFake().Criar()).ValidarAsync(senha));
        Assert.Equal(0, fake.Chamadas);
    }
    [Theory]
    [InlineData("Árvore 7!xyz")]
    [InlineData("Abcdefg12!")]
    public async Task AceitaSenhaValida(string senha)
    {
        var fake = new Fake(ResultadoVerificacaoSenha.NaoEncontrada);
        await new PoliticaSenhaService(fake, new ParametrosSegurancaFake().Criar()).ValidarAsync(senha);
        Assert.Equal(senha, fake.Senha);
    }
    [Theory]
    [InlineData(ResultadoVerificacaoSenha.Comprometida)]
    
    public async Task RejeitaResultadoNaoSeguro(ResultadoVerificacaoSenha resultado)
        => await Assert.ThrowsAsync<DadosInvalidosException>(() => new PoliticaSenhaService(new Fake(resultado), new ParametrosSegurancaFake().Criar()).ValidarAsync("Árvore 7!xyz"));
    [Fact]
    public async Task IndisponibilidadeDeveLancarExcecaoEspecifica()
        => await Assert.ThrowsAsync<VerificacaoSenhaIndisponivelException>(() => new PoliticaSenhaService(new Fake(ResultadoVerificacaoSenha.Indisponivel), new ParametrosSegurancaFake().Criar()).ValidarAsync("Árvore 7!xyz"));
    [Fact]
    public async Task RejeitaAcimaDoLimite()
        => await Assert.ThrowsAsync<DadosInvalidosException>(() => new PoliticaSenhaService(new Fake(ResultadoVerificacaoSenha.NaoEncontrada), new ParametrosSegurancaFake().Criar()).ValidarAsync("Aa1!" + new string('x', 125)));
    [Fact]
    public async Task ToleranteAceitaIndisponibilidade()
    {
        var p = new ParametrosSegurancaFake(); p.Definir("MODO_VERIFICACAO", "TOLERANTE", "TEXTO");
        await new PoliticaSenhaService(new Fake(ResultadoVerificacaoSenha.Indisponivel), p.Criar()).ValidarAsync("Árvore 7!xyz");
    }
    [Fact]
    public async Task ToleranteRejeitaComprometida()
    {
        var p = new ParametrosSegurancaFake(); p.Definir("MODO_VERIFICACAO", "TOLERANTE", "TEXTO");
        await Assert.ThrowsAsync<DadosInvalidosException>(() => new PoliticaSenhaService(new Fake(ResultadoVerificacaoSenha.Comprometida), p.Criar()).ValidarAsync("Árvore 7!xyz"));
    }
    [Fact]
    public async Task VerificacaoDesativadaNaoConsulta()
    {
        var p = new ParametrosSegurancaFake(); p.Definir("VERIFICAR_COMPROMETIDAS", "false");
        var f = new Fake(ResultadoVerificacaoSenha.Comprometida);
        await new PoliticaSenhaService(f,p.Criar()).ValidarAsync("Árvore 7!xyz"); Assert.Equal(0,f.Chamadas);
    }
    [Fact]
    public async Task TimeoutConfigurado()
    {
        var p = new ParametrosSegurancaFake(); p.Definir("TIMEOUT_VERIFICACAO_SEGUNDOS", "7", "INTEIRO");
        var f = new Fake(ResultadoVerificacaoSenha.NaoEncontrada);
        await new PoliticaSenhaService(f,p.Criar()).ValidarAsync("Árvore 7!xyz"); Assert.Equal(7,f.Timeout);
    }
    [Theory]
    [InlineData("COMPRIMENTO_MINIMO","9","INTEIRO")]
    [InlineData("COMPRIMENTO_MAXIMO","257","INTEIRO")]
    [InlineData("COMPRIMENTO_MINIMO","129","INTEIRO")]
    [InlineData("TIMEOUT_VERIFICACAO_SEGUNDOS","11","INTEIRO")]
    [InlineData("MODO_VERIFICACAO","INVALIDO","TEXTO")]
    [InlineData("EXIGIR_NUMERO","sim","BOOLEANO")]
    public async Task ConfiguracaoInvalida(string chave,string valor,string tipo)
    {
        var p = new ParametrosSegurancaFake(); p.Definir(chave,valor,tipo);
        var f = new Fake(ResultadoVerificacaoSenha.NaoEncontrada);
        await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => new PoliticaSenhaService(f,p.Criar()).ValidarAsync("Árvore 7!xyz")); Assert.Equal(0,f.Chamadas);
    }
    [Fact]
    public async Task MaximoUnicodeConfiguravel()
    {
        var p = new ParametrosSegurancaFake(); p.Definir("COMPRIMENTO_MAXIMO","256","INTEIRO");
        var senha = "Aa1!" + string.Concat(Enumerable.Repeat("😀",252));
        await new PoliticaSenhaService(new Fake(ResultadoVerificacaoSenha.NaoEncontrada),p.Criar()).ValidarAsync(senha);
    }
    [Fact]
    public async Task ComplexidadeEListaConfiguraveis()
    {
        var p = new ParametrosSegurancaFake();
        foreach(var chave in new[]{"EXIGIR_MAIUSCULA","EXIGIR_MINUSCULA","EXIGIR_NUMERO","EXIGIR_ESPECIAL","VERIFICAR_COMUNS"}) p.Definir(chave,"false");
        var service = new PoliticaSenhaService(new Fake(ResultadoVerificacaoSenha.NaoEncontrada),p.Criar());
        await service.ValidarAsync("abcdefghij"); await service.ValidarAsync("Password123!");
    }
    private sealed class Fake(ResultadoVerificacaoSenha resultado) : IVerificadorSenhaComprometida
    {
        public int Timeout { get; private set; }
        public int Chamadas { get; private set; }
        public string? Senha { get; private set; }
        public Task<ResultadoVerificacaoSenha> VerificarAsync(string senha, int timeoutSegundos, CancellationToken cancellationToken = default)
        { Chamadas++; Timeout = timeoutSegundos; Senha = senha; return Task.FromResult(resultado); }
    }
}
