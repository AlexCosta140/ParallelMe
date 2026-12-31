using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Services.Seguranca;
namespace ParallelMe.Tests.Seguranca;
internal sealed class ParametrosSegurancaFake : IParametroSistemaService
{
    private readonly Dictionary<string, ParametroSistemaLeitura> dados = new();
    public ParametrosSegurancaFake()
    {
        Definir("COMPRIMENTO_MINIMO", "10", "INTEIRO");
        Definir("COMPRIMENTO_MAXIMO", "128", "INTEIRO");
        Definir("EXIGIR_MAIUSCULA", "true", "BOOLEANO");
        Definir("EXIGIR_MINUSCULA", "true", "BOOLEANO");
        Definir("EXIGIR_NUMERO", "true", "BOOLEANO");
        Definir("EXIGIR_ESPECIAL", "true", "BOOLEANO");
        Definir("VERIFICAR_COMUNS", "true", "BOOLEANO");
        Definir("VERIFICAR_COMPROMETIDAS", "true", "BOOLEANO");
        Definir("TIMEOUT_VERIFICACAO_SEGUNDOS", "3", "INTEIRO");
        Definir("MODO_VERIFICACAO", "RIGOROSO", "TEXTO");
        DefinirInteiro("SEGURANCA.LOGIN.MAX_FALHAS", "5");
        DefinirInteiro("SEGURANCA.LOGIN.BLOQUEIO_MINUTOS", "15");
        DefinirInteiro("SEGURANCA.SESSOES.DURACAO_DIAS", "30");
    }
    private void DefinirInteiro(string chave, string valor)
        => dados[chave] = new(chave, "INTEIRO", valor, true);

    public void Definir(string chave, string valor, string tipo = "BOOLEANO")
    {
        chave = "SEGURANCA.SENHAS." + chave;
        dados[chave] = new(chave,tipo,valor,true);
    }
    public Task<ParametrosSistema> ObterObrigatoriosAsync(IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var p = new ParametrosSistema(dados.Values.Where(x => chaves.Contains(x.Chave)));
        foreach(var chave in chaves) p.ValidarObrigatorio(chave);
        return Task.FromResult(p);
    }
    public ConfiguracoesSeguranca Criar() => new(this);
}
