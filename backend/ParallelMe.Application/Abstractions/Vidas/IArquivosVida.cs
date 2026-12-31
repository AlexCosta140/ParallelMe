using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Vidas;

public sealed record ArquivoVida(Guid ArquivoId, Guid HistoriaId, string Historia, string NomeOriginal,
    string TipoMime, long TamanhoBytes, DateTime DataUpload, bool Capa);

public interface IArquivosVida
{
    Task<List<ArquivoVida>?> ListarArquivosAsync(Guid usuario, Guid vida, Guid? historia, int pagina, CancellationToken ct,
        string? nome = null, string? categoria = null, DateTime? desde = null, DateTime? antesDe = null);
    Task<ConteudoAnexoHistoria?> BaixarArquivoAsync(Guid usuario, Guid vida, Guid arquivo, CancellationToken ct);
}
