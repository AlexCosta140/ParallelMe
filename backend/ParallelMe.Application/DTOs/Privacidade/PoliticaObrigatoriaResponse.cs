namespace ParallelMe.Application.DTOs.Privacidade;

public record PoliticaObrigatoriaResponse(
    Guid PoliticaPrivacidadeId,
    string TipoPolitica,
    string Codigo,
    string Versao,
    string Titulo,
    string Conteudo,
    string? URLPublica,
    bool Obrigatoria
);