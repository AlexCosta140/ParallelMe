using ParallelMe.Application.Abstractions.Usuarios;
using ParallelMe.Application.DTOs.Usuarios;
namespace ParallelMe.Application.Services.Usuarios;
public sealed class PerfilUsuarioService(IUsuarioRepository repository, ValidacaoDadosPessoais validacao) : IPerfilUsuarioService
{
    public Task<PerfilUsuarioResponse?> ObterAsync(Guid id, CancellationToken ct = default) => repository.ObterPerfilAsync(id, ct);
    public async Task<bool> AtualizarAsync(Guid id, AtualizarPerfilUsuarioRequest request, CancellationToken ct = default)
    {
        var original = await repository.ObterPerfilAsync(id, ct);
        if (original is null) return false;
        await validacao.ValidarAsync(request.Nome, request.Sobrenome, request.DataNascimento, original.DataNascimento, ct);
        return await repository.AtualizarPerfilAsync(original, request with { Nome = request.Nome.Trim(), Sobrenome = request.Sobrenome.Trim() }, ct);
    }
}
