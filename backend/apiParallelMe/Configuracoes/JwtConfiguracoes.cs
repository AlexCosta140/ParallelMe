namespace apiParallelMe.Configuracoes;

public sealed class JwtConfiguracoes
{
    public const string Secao = "Jwt";

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
}