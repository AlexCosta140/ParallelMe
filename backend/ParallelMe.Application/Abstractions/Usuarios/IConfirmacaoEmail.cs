namespace ParallelMe.Application.Abstractions.Usuarios;

public interface IConfirmacaoEmail
{
    Task SolicitarAsync(string email, CancellationToken ct);
    Task<bool> ConfirmarAsync(string email, string codigo, CancellationToken ct);
}
