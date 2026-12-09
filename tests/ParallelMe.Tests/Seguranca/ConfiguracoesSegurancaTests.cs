using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;
using ParallelMe.Application.Services.Seguranca;
namespace ParallelMe.Tests.Seguranca;
public class ConfiguracoesSegurancaTests
{
    [Fact]
    public async Task RecuperacaoEHistoricoValidos()
    {
        var s = new ConfiguracoesSeguranca(new Fake(5,10));
        Assert.Equal(5,await s.ObterHistoricoAsync());
        Assert.Equal(new ConfiguracaoRecuperacao(10,5,3,15,10,15),await s.ObterRecuperacaoAsync());
    }
    [Theory]
    [InlineData(4)] [InlineData(25)]
    public async Task HistoricoInvalido(int n) => await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => new ConfiguracoesSeguranca(new Fake(n,10)).ObterHistoricoAsync());
    [Theory]
    [InlineData(0)] [InlineData(31)]
    public async Task ValidadeInvalida(int n) => await Assert.ThrowsAsync<ParametroSistemaIndisponivelException>(() => new ConfiguracoesSeguranca(new Fake(5,n)).ObterRecuperacaoAsync());
    private sealed class Fake(int historico,int validade) : IParametroSistemaService
    {
        public Task<ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves,CancellationToken cancellationToken=default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var valores = new Dictionary<string,int> {
                ["SEGURANCA.SENHAS.HISTORICO_QUANTIDADE"]=historico,
                ["SEGURANCA.RECUPERACAO_SENHA.VALIDADE_MINUTOS"]=validade,
                ["SEGURANCA.RECUPERACAO_SENHA.MAX_TENTATIVAS_TOKEN"]=5,
                ["SEGURANCA.RECUPERACAO_SENHA.MAX_SOLICITACOES_CONTA"]=3,
                ["SEGURANCA.RECUPERACAO_SENHA.JANELA_SOLICITACOES_MINUTOS"]=15,
                ["SEGURANCA.RECUPERACAO_SENHA.MAX_SOLICITACOES_IP"]=10,
                ["SEGURANCA.RECUPERACAO_SENHA.JANELA_SOLICITACOES_IP_MINUTOS"]=15 };
            return Task.FromResult(new ParametrosSistema(chaves.Select(c=>new ParametroSistemaLeitura(c,"INTEIRO",valores[c].ToString(System.Globalization.CultureInfo.InvariantCulture),true))));
        }
    }
}
