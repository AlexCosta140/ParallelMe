using ParallelMe.Application.DTOs.Usuarios;
using ParallelMe.Application.Abstractions.Seguranca;
using ParallelMe.Domain.Entities.Usuarios;

namespace ParallelMe.Application.Abstractions.Usuarios;

public interface IUsuarioRepository
{
    Task<PerfilUsuarioResponse?> ObterPerfilAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
    Task<bool> AtualizarPerfilAsync(PerfilUsuarioResponse original, AtualizarPerfilUsuarioRequest request, CancellationToken ct = default) => throw new NotSupportedException();

    Task<Usuario?> ObterPorIdAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default);

    Task<Usuario?> ObterPorEmailNormalizadoAsync(
        string emailNormalizado,
        CancellationToken cancellationToken = default);

    Task<bool> EmailExisteAsync(
        string emailNormalizado,
        CancellationToken cancellationToken = default);

    Task AdicionarAsync(
        Usuario usuario,
        CancellationToken cancellationToken = default);

    Task SalvarAlteracoesAsync(
        CancellationToken cancellationToken = default);

    // Somente uma falha vinculada à credencial verificada pode alterar o contador.
    Task<DateTime?> RegistrarFalhaLoginAsync(
        CredencialAutenticacao original, short limiteTentativas,
        int duracaoBloqueioMinutos, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Registro transacional não implementado.");

    Task<DateTime?> RegistrarFalhaLoginAsync(
        Guid usuarioId,
        short limiteTentativas,
        int duracaoBloqueioMinutos,
        CancellationToken cancellationToken = default);

    Task<bool> RegistrarLoginBemSucedidoAsync(
        Guid usuarioId,
        CancellationToken cancellationToken = default);
}
