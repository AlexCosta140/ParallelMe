namespace ParallelMe.Application.Services.Admin;

public sealed record RegraParametroOperacional(string Chave, int Minimo, int Maximo)
{
    public bool Aceita(int valor) => valor >= Minimo && valor <= Maximo;
}

public static class GruposParametrosOperacionais
{
    public const string ConfirmacaoEmail = "confirmacao-email";
    public const string RecuperacaoSenha = "recuperacao-senha";
    public const string ConvitesVida = "convites-vida";
    public const string RegrasVida = "regras-vida";
    public const string ComprimentoSenha = "comprimento-senha";
    public const string HistoricoSenha = "historico-senha";
    public const string VerificacaoSenha = "verificacao-senha";
    public const string BloqueioLogin = "bloqueio-login";
    public const string DuracaoSessao = "duracao-sessao";

    public static readonly RegraParametroOperacional SenhaMinimo = new("SEGURANCA.SENHAS.COMPRIMENTO_MINIMO", 10, 128);
    public static readonly RegraParametroOperacional SenhaMaximo = new("SEGURANCA.SENHAS.COMPRIMENTO_MAXIMO", 10, 256);
    public static readonly RegraParametroOperacional SenhaHistorico = new("SEGURANCA.SENHAS.HISTORICO_QUANTIDADE", 5, 24);
    public static readonly RegraParametroOperacional SenhaTimeout = new("SEGURANCA.SENHAS.TIMEOUT_VERIFICACAO_SEGUNDOS", 1, 10);
    public static readonly RegraParametroOperacional LoginFalhas = new("SEGURANCA.LOGIN.MAX_FALHAS", 3, 5);
    public static readonly RegraParametroOperacional LoginTempoBloqueio = new("SEGURANCA.LOGIN.BLOQUEIO_MINUTOS", 15, 60);
    public static readonly RegraParametroOperacional SessaoDias = new("SEGURANCA.SESSOES.DURACAO_DIAS", 1, 30);

    public static readonly RegraParametroOperacional EmailValidade = new("USUARIOS.CONFIRMACAO_EMAIL.VALIDADE_MINUTOS", 1, 60);
    public static readonly RegraParametroOperacional EmailTentativas = new("USUARIOS.CONFIRMACAO_EMAIL.MAX_TENTATIVAS", 1, 10);
    public static readonly RegraParametroOperacional EmailReenvio = new("USUARIOS.CONFIRMACAO_EMAIL.REENVIO_SEGUNDOS", 30, 3600);
    public static readonly RegraParametroOperacional RecuperacaoValidade = new("SEGURANCA.RECUPERACAO_SENHA.VALIDADE_MINUTOS", 1, 30);
    public static readonly RegraParametroOperacional RecuperacaoTentativas = new("SEGURANCA.RECUPERACAO_SENHA.MAX_TENTATIVAS_TOKEN", 1, 10);
    public static readonly RegraParametroOperacional RecuperacaoMaxConta = new("SEGURANCA.RECUPERACAO_SENHA.MAX_SOLICITACOES_CONTA", 1, 10);
    public static readonly RegraParametroOperacional RecuperacaoJanelaConta = new("SEGURANCA.RECUPERACAO_SENHA.JANELA_SOLICITACOES_MINUTOS", 1, 1440);
    public static readonly RegraParametroOperacional RecuperacaoMaxIp = new("SEGURANCA.RECUPERACAO_SENHA.MAX_SOLICITACOES_IP", 1, 100);
    public static readonly RegraParametroOperacional RecuperacaoJanelaIp = new("SEGURANCA.RECUPERACAO_SENHA.JANELA_SOLICITACOES_IP_MINUTOS", 1, 1440);
    public static readonly RegraParametroOperacional ConviteValidade = new("VIDAS.CONVITES.VALIDADE_DIAS", 1, 90);
    public static readonly RegraParametroOperacional ConviteLimite = new("VIDAS.CONVITES.LIMITE_PENDENTES", 1, 1000);
    public static readonly RegraParametroOperacional ConviteIntervalo = new("VIDAS.CONVITES.INTERVALO_ENVIO_MINUTOS", 1, 1440);
    public static readonly RegraParametroOperacional TransferenciaValidade = new("VIDAS.TRANSFERENCIA.VALIDADE_DIAS", 1, 90);
    public static readonly RegraParametroOperacional CategoriaLimite = new("VIDAS.CATEGORIAS.LIMITE_PERSONALIZADAS", 1, int.MaxValue);

    private static readonly IReadOnlyList<RegraParametroOperacional> Email = Array.AsReadOnly(
        new[] { EmailValidade, EmailTentativas, EmailReenvio });
    private static readonly IReadOnlyList<RegraParametroOperacional> Recuperacao = Array.AsReadOnly(
        new[] { RecuperacaoValidade, RecuperacaoTentativas, RecuperacaoMaxConta, RecuperacaoJanelaConta,
            RecuperacaoMaxIp, RecuperacaoJanelaIp });
    private static readonly IReadOnlyList<RegraParametroOperacional> Convites = Array.AsReadOnly(
        new[] { ConviteValidade, ConviteLimite, ConviteIntervalo });
    private static readonly IReadOnlyList<RegraParametroOperacional> Vida = Array.AsReadOnly(
        new[] { TransferenciaValidade, CategoriaLimite });

    public static bool GrupoDeAutenticacao(string grupo)
        => grupo is ComprimentoSenha or HistoricoSenha or VerificacaoSenha or BloqueioLogin or DuracaoSessao;

    public static bool ComprimentosCompativeis(int minimo, int maximo) => maximo >= minimo;

    public static IReadOnlyList<RegraParametroOperacional> Obter(string grupo) => grupo switch
    {
        ConfirmacaoEmail => Email,
        RecuperacaoSenha => Recuperacao,
        ConvitesVida => Convites,
        RegrasVida => Vida,
        ComprimentoSenha => [SenhaMinimo, SenhaMaximo],
        HistoricoSenha => [SenhaHistorico],
        VerificacaoSenha => [SenhaTimeout],
        BloqueioLogin => [LoginFalhas, LoginTempoBloqueio],
        DuracaoSessao => [SessaoDias],
        _ => []
    };
}
