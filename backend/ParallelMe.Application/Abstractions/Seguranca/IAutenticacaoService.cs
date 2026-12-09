using ParallelMe.Application.DTOs.Seguranca;

namespace ParallelMe.Application.Abstractions.Seguranca;

public interface IAutenticacaoService
{
    Task<AutenticarUsuarioResponse> AutenticarAsync(
        AutenticarUsuarioRequest request,
        string? enderecoIP,
        string? userAgent,
        CancellationToken cancellationToken = default);

    Task<RenovarTokenResponse> RenovarAsync(
        RenovarTokenRequest request,
        CancellationToken cancellationToken = default);
    
    Task EncerrarSessaoAsync(
        Guid usuarioId,
        Guid sessaoId,
        CancellationToken cancellationToken = default);

    Task EncerrarTodasSessoesAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default);
}