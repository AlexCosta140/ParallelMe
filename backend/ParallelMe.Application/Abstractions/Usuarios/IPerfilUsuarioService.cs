using ParallelMe.Application.DTOs.Usuarios;
namespace ParallelMe.Application.Abstractions.Usuarios;
public interface IPerfilUsuarioService
{
    Task<PerfilUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default);
    Task<bool> AtualizarAsync(Guid id, AtualizarPerfilUsuarioRequest request, CancellationToken ct = default);
}
