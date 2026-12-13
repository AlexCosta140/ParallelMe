namespace ParallelMe.Application.DTOs.Seguranca;

public sealed record AutenticarUsuarioRequest(
    string Email,
    string Senha,
    string? SegundoFator = null
);