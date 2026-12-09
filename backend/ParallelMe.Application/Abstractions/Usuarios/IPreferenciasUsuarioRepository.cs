using ParallelMe.Application.DTOs.Usuarios;
namespace ParallelMe.Application.Abstractions.Usuarios;
public interface IPreferenciasUsuarioRepository
{
    Task<PreferenciasUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default);
    Task<bool> AtualizarAsync(Guid id, PreferenciasUsuarioResponse dados, CancellationToken ct = default);
}
