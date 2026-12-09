namespace ParallelMe.Application.DTOs.Seguranca;

public sealed record TokenAcessoGerado(
    string Token,
    DateTime ExpiraEm
);