using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Application.Services.Seguranca;

public sealed record ConfiguracaoSenha(int Minimo, int Maximo, bool Maiuscula, bool Minuscula,
    bool Numero, bool Especial, bool Comuns, bool Comprometidas, int TimeoutSegundos, bool Rigoroso);
public sealed record ConfiguracaoRecuperacao(int ValidadeMinutos, int MaxTentativas,
    int MaxConta, int JanelaConta, int MaxIP, int JanelaIP);

public sealed class ConfiguracoesSeguranca(IParametroSistemaService parametros)
{
    private const string S = "SEGURANCA.SENHAS.";
    private const string R = "SEGURANCA.RECUPERACAO_SENHA.";
    private static int Limite(ParametrosSistema p, string chave, int min, int max)
    {
        var v = p.ObterInteiro(chave);
        if (v < min || v > max) throw new ParametroSistemaIndisponivelException($"Parâmetro fora dos limites: {chave}.");
        return v;
    }
    public async Task<ConfiguracaoSenha> ObterSenhaAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync([
            S + "COMPRIMENTO_MINIMO",
            S + "COMPRIMENTO_MAXIMO",
            S + "EXIGIR_MAIUSCULA",
            S + "EXIGIR_MINUSCULA",
            S + "EXIGIR_NUMERO",
            S + "EXIGIR_ESPECIAL",
            S + "VERIFICAR_COMUNS",
            S + "VERIFICAR_COMPROMETIDAS",
            S + "TIMEOUT_VERIFICACAO_SEGUNDOS",
            S + "MODO_VERIFICACAO"], ct);
        var min = Limite(p, S + "COMPRIMENTO_MINIMO", 10, 128);
        var max = Limite(p, S + "COMPRIMENTO_MAXIMO", 10, 256);
        if (max < min) throw new ParametroSistemaIndisponivelException("Comprimentos de senha incompatíveis.");
        var rigoroso = p.ObterTexto(S + "MODO_VERIFICACAO") switch
        {
            "RIGOROSO" => true, "TOLERANTE" => false,
            _ => throw new ParametroSistemaIndisponivelException("Modo de verificação inválido.")
        };
        return new(min, max, p.ObterBooleano(S + "EXIGIR_MAIUSCULA"),
            p.ObterBooleano(S + "EXIGIR_MINUSCULA"), p.ObterBooleano(S + "EXIGIR_NUMERO"),
            p.ObterBooleano(S + "EXIGIR_ESPECIAL"), p.ObterBooleano(S + "VERIFICAR_COMUNS"),
            p.ObterBooleano(S + "VERIFICAR_COMPROMETIDAS"), Limite(p, S + "TIMEOUT_VERIFICACAO_SEGUNDOS", 1, 10), rigoroso);
    }
    public async Task<int> ObterHistoricoAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync([S + "HISTORICO_QUANTIDADE"], ct);
        return Limite(p, S + "HISTORICO_QUANTIDADE", 5, 24);
    }
    public async Task<ConfiguracaoRecuperacao> ObterRecuperacaoAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync([R + "VALIDADE_MINUTOS", R + "MAX_TENTATIVAS_TOKEN",
            R + "MAX_SOLICITACOES_CONTA", R + "JANELA_SOLICITACOES_MINUTOS", R + "MAX_SOLICITACOES_IP", R + "JANELA_SOLICITACOES_IP_MINUTOS"], ct);
        return new(Limite(p,R+"VALIDADE_MINUTOS",1,30), Limite(p,R+"MAX_TENTATIVAS_TOKEN",1,10),
            Limite(p,R+"MAX_SOLICITACOES_CONTA",1,10), Limite(p,R+"JANELA_SOLICITACOES_MINUTOS",1,1440),
            Limite(p,R+"MAX_SOLICITACOES_IP",1,100), Limite(p,R+"JANELA_SOLICITACOES_IP_MINUTOS",1,1440));
    }
}
