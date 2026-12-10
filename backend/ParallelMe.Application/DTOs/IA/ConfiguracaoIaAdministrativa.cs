namespace ParallelMe.Application.DTOs.IA;

public sealed record ConfiguracaoIaAdministrativa(string Plano, string Funcao, string NomeFuncao,
    bool FuncaoAtiva, string? Provedor, bool? ProvedorAtivo, string? Modelo, bool? ModeloAtivo,
    int? VersaoConfiguracao, long? CreditosPorResposta, int? MaxTokensSaida,
    string? ModeloComplexo, int? LimiarCaracteres);
