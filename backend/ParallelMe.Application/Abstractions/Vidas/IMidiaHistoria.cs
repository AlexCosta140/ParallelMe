namespace ParallelMe.Application.Abstractions.Vidas;

public sealed record FormatoMidiaHistoria(string TipoMime, string Categoria, bool Visualizavel);

public static class FormatosMidiaHistoria
{
    public const int LimiteBytes = 10 * 1024 * 1024;
    public const string Binario = "application/octet-stream";

    public static IReadOnlyList<FormatoMidiaHistoria> Reconhecidos { get; } = Array.AsReadOnly(new FormatoMidiaHistoria[]
    {
        new("image/png", "imagem", true),
        new("image/jpeg", "imagem", true),
        new("image/gif", "imagem", true),
        new("image/webp", "imagem", true),
        new("audio/wav", "audio", true),
        new("audio/mpeg", "audio", true),
        new("audio/mp4", "audio", true),
        new("video/mp4", "video", true),
        new("application/pdf", "documento", false)
    });

    public static bool PodeVisualizar(string tipoMime)
        => Reconhecidos.Any(f => f.TipoMime == tipoMime && f.Visualizavel);
}

public sealed record MidiaHistoria(Guid ArquivoId, string NomeOriginal, string TipoMime, long TamanhoBytes,
    DateTime DataUpload, bool Capa)
{
    public bool Visualizavel => FormatosMidiaHistoria.PodeVisualizar(TipoMime);
}

public sealed record VisualizacaoMidiaHistoria(string TipoMime, byte[]? Conteudo);

public interface IMidiaHistoria
{
    Task<IReadOnlyList<MidiaHistoria>?> ListarMidiasAsync(Guid usuario, Guid vida, Guid historia, string? categoria,
        int pagina, CancellationToken ct);
    Task<MidiaHistoria?> ObterMidiaAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo, CancellationToken ct);
    Task<VisualizacaoMidiaHistoria?> VisualizarMidiaAsync(Guid usuario, Guid vida, Guid historia, Guid arquivo,
        CancellationToken ct);
}
