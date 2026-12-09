namespace ParallelMe.Domain.Entities.Usuarios;

public enum StatusContaEnum : byte
{
    PendenteConfirmacao = 1,
    Ativa = 2,
    Suspensa = 3,
    Bloqueada = 4,
    Encerrada = 5
}