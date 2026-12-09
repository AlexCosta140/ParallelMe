namespace ParallelMe.Application.DTOs.Seguranca;

public sealed record RenovarTokenResponse(
    bool Sucesso,
    string Codigo,
    string Mensagem,
    string? AccessToken,
    string? RefreshToken,
    DateTime? AccessTokenExpiraEm,
    bool ExigeTrocaSenha);