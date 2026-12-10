using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public interface ICategoriasConteudo
{
    Task<IReadOnlyList<CategoriaConteudo>?> ListarAsync(Guid usuario, Guid vida, TipoCategoriaConteudo tipo,
        bool incluirInativas, int pagina, CancellationToken ct);

    Task<(ResultadoCategoriaConteudo Resultado, Guid Id)> GravarAsync(Guid usuario, Guid vida, TipoCategoriaConteudo tipo,
        Guid? categoria, CategoriaConteudoRequest? dados, CancellationToken ct);
}
