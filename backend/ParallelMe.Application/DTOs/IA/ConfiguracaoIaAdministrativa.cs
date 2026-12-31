namespace ParallelMe.Application.DTOs.IA;

public sealed record ConfiguracaoIaAdministrativa(string Plano, string Funcao, string NomeFuncao,
    bool FuncaoAtiva, string? Provedor, bool? ProvedorAtivo, string? Modelo, bool? ModeloAtivo,
    int? VersaoConfiguracao, long? CreditosPorResposta, int? MaxTokensSaida,
    string? ModeloComplexo, int? LimiarCaracteres);

public sealed class EditarConfiguracaoIa
{
    public int? VersaoAtual { get; init; }
    public string Provedor { get; init; } = "";
    public string Modelo { get; init; } = "";
    public long CreditosPorResposta { get; init; }
    public int MaxTokensSaida { get; init; }
    public string? ModeloComplexo { get; init; }
    public int? LimiarCaracteres { get; init; }
    public string? Motivo { get; init; }
}

public enum ResultadoEdicaoIa { Sucesso, Proibido, Invalido, Conflito }

public sealed record RevisaoConfiguracaoIa(int VersaoConfiguracao, string Provedor, string Modelo,
    long? CreditosPorResposta, int? MaxTokensSaida, DateTime DataAlteracao);
