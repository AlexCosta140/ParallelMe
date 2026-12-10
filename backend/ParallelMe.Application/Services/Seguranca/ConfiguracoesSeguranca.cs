using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;
using ParallelMe.Application.Exceptions;

using ParallelMe.Application.Services.Admin;
using static ParallelMe.Application.Services.Admin.GruposParametrosOperacionais;

namespace ParallelMe.Application.Services.Seguranca;

public sealed record ConfiguracaoSenha(int Minimo, int Maximo, bool Maiuscula, bool Minuscula,
    bool Numero, bool Especial, bool Comuns, bool Comprometidas, int TimeoutSegundos, bool Rigoroso);
public sealed record ConfiguracaoRecuperacao(int ValidadeMinutos, int MaxTentativas,
    int MaxConta, int JanelaConta, int MaxIP, int JanelaIP);

public sealed record ConfiguracaoLogin(short MaxFalhas, int BloqueioMinutos, int DuracaoSessaoDias);

public sealed class ConfiguracoesSeguranca(IParametroSistemaService parametros)
{
    private const string S = "SEGURANCA.SENHAS.";
    private static int Limite(ParametrosSistema p, RegraParametroOperacional regra)
    {
        var v = p.ObterInteiro(regra.Chave);
        if (!regra.Aceita(v))
            throw new ParametroSistemaIndisponivelException($"Parâmetro fora dos limites: {regra.Chave}.");
        return v;
    }
    public async Task<ConfiguracaoSenha> ObterSenhaAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync([
            SenhaMinimo.Chave,
            SenhaMaximo.Chave,
            S + "EXIGIR_MAIUSCULA",
            S + "EXIGIR_MINUSCULA",
            S + "EXIGIR_NUMERO",
            S + "EXIGIR_ESPECIAL",
            S + "VERIFICAR_COMUNS",
            S + "VERIFICAR_COMPROMETIDAS",
            SenhaTimeout.Chave,
            S + "MODO_VERIFICACAO"], ct);
        var min = Limite(p, SenhaMinimo);
        var max = Limite(p, SenhaMaximo);
        if (!ComprimentosCompativeis(min, max)) throw new ParametroSistemaIndisponivelException("Comprimentos de senha incompatíveis.");
        var rigoroso = p.ObterTexto(S + "MODO_VERIFICACAO") switch
        {
            "RIGOROSO" => true, "TOLERANTE" => false,
            _ => throw new ParametroSistemaIndisponivelException("Modo de verificação inválido.")
        };
        return new(min, max, p.ObterBooleano(S + "EXIGIR_MAIUSCULA"),
            p.ObterBooleano(S + "EXIGIR_MINUSCULA"), p.ObterBooleano(S + "EXIGIR_NUMERO"),
            p.ObterBooleano(S + "EXIGIR_ESPECIAL"), p.ObterBooleano(S + "VERIFICAR_COMUNS"),
            p.ObterBooleano(S + "VERIFICAR_COMPROMETIDAS"), Limite(p, SenhaTimeout), rigoroso);
    }
    public async Task<int> ObterHistoricoAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync([SenhaHistorico.Chave], ct);
        return Limite(p, SenhaHistorico);
    }
    public async Task<ConfiguracaoRecuperacao> ObterRecuperacaoAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync(Obter(RecuperacaoSenha).Select(r => r.Chave).ToArray(), ct);
        return new(Valor(RecuperacaoValidade), Valor(RecuperacaoTentativas), Valor(RecuperacaoMaxConta),
            Valor(RecuperacaoJanelaConta), Valor(RecuperacaoMaxIp), Valor(RecuperacaoJanelaIp));

        int Valor(RegraParametroOperacional regra) => Limite(p, regra);
    }

    public async Task<ConfiguracaoLogin> ObterLoginAsync(CancellationToken ct = default)
    {
        var p = await parametros.ObterObrigatoriosAsync([LoginFalhas.Chave, LoginTempoBloqueio.Chave, SessaoDias.Chave], ct);
        return new((short)Limite(p, LoginFalhas), Limite(p, LoginTempoBloqueio), Limite(p, SessaoDias));
    }
}
