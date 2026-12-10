namespace ParallelMe.Application.Abstractions.Usuarios;

public interface IAlteracaoEmail
{
    Task<bool> SolicitarAsync(Guid usuario, Guid sessao, string email, string senha, CancellationToken ct);
    Task<bool?> ConfirmarAsync(Guid usuario, Guid sessao, string email, string senha, string codigo, CancellationToken ct);
}
