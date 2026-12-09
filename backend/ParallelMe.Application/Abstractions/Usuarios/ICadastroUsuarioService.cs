using ParallelMe.Application.DTOs.Usuarios;

namespace ParallelMe.Application.Abstractions.Usuarios;

public interface ICadastroUsuarioService
{
    Task<CadastrarUsuarioResponse> CadastrarAsync(
        CadastrarUsuarioRequest request,
        CancellationToken cancellationToken = default);
}