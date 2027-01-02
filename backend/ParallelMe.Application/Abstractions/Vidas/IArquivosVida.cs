using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public sealed record ArquivoVida(Guid ArquivoId, Guid HistoriaId, string Historia, string NomeOriginal,
    string TipoMime, long TamanhoBytes, DateTime DataUpload, bool Capa, Guid? CategoriaHistoriaId, string? NomeCategoriaHistoria);

public sealed record CategoriaArquivosVida(Guid? CategoriaHistoriaId, string? Nome);

public interface IArquivosVida
{
    Task<List<ArquivoVida>?> ListarArquivosAsync(Guid usuario, Guid vida, Guid? historia, int pagina, CancellationToken ct,
        string? nome = null, string? categoria = null, DateTime? desde = null, DateTime? antesDe = null,
        Guid? categoriaHistoriaId = null, bool semCategoria = false);
    Task<List<CategoriaArquivosVida>?> ListarCategoriasAsync(Guid usuario, Guid vida, CancellationToken ct);
    Task<ConteudoAnexoHistoria?> BaixarArquivoAsync(Guid usuario, Guid vida, Guid arquivo, CancellationToken ct);
}
