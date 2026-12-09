using ParallelMe.Application.DTOs.Usuarios;
namespace ParallelMe.Application.Abstractions.Usuarios;
public interface IPreferenciasUsuarioService
{
    Task<PreferenciasUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default);
    Task<bool> AtualizarAsync(Guid id, AtualizarPreferenciasUsuarioRequest dados, CancellationToken ct = default);
}
