namespace ParallelMe.Application.DTOs.Seguranca;

public sealed record RefreshTokenGerado(
    string Token,
    byte[] Hash
);