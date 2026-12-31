namespace ParallelMe.Application.Abstractions.Usuarios;

public sealed record FotoPerfil(string TipoMime, byte[] Conteudo);
public enum StatusFotoPerfil { Sucesso, NaoEncontrado, Invalida }

public interface IFotoPerfil
{
    const int LimiteBytes = 2 * 1024 * 1024;

    Task<FotoPerfil?> ObterAsync(Guid leitor, Guid titular, CancellationToken ct);
    Task<StatusFotoPerfil> SalvarAsync(Guid usuario, byte[] conteudo, CancellationToken ct);
    Task<StatusFotoPerfil> RemoverAsync(Guid usuario, CancellationToken ct);
}
