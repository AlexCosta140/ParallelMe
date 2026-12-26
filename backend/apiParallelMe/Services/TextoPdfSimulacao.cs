using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace apiParallelMe.Services;

internal static class TextoPdfSimulacao
{
    private const int MaximoPaginas = 3;
    private const int MaximoCaracteres = 3000;

    internal sealed record Trecho(string Texto, int PaginasLidas, int TotalPaginas, bool Parcial);

    internal static Trecho? Extrair(byte[] conteudo, CancellationToken ct)
    {
        if (conteudo.Length is < 8 or > 1_048_576 ||
            !conteudo.AsSpan().StartsWith("%PDF-"u8))
            return null;

        try
        {
            using var documento = PdfDocument.Open(conteudo);
            var trecho = new StringBuilder(MaximoCaracteres);
            var paginas = 0;
            var textoCortado = false;
            for (var numero = 1; numero <= Math.Min(MaximoPaginas, documento.NumberOfPages); numero++)
            {
                ct.ThrowIfCancellationRequested();
                paginas++;
                var texto = ContentOrderTextExtractor.GetText(documento.GetPage(numero)).Trim();
                if (texto.Length == 0) continue;
                var separador = trecho.Length > 0 ? 1 : 0;
                var restante = MaximoCaracteres - trecho.Length - separador;
                var limite = Math.Min(restante, texto.Length);
                if (limite > 0 && limite < texto.Length && char.IsHighSurrogate(texto[limite - 1]))
                    limite--;
                if (limite > 0)
                {
                    if (separador != 0) trecho.Append('\n');
                    trecho.Append(texto.AsSpan(0, limite));
                }
                textoCortado = limite < texto.Length;
                if (textoCortado || trecho.Length == MaximoCaracteres) break;
            }
            return new(trecho.ToString(), paginas, documento.NumberOfPages,
                textoCortado || paginas < documento.NumberOfPages);
        }
        catch (Exception erro) when (erro is not (OperationCanceledException or OutOfMemoryException))
        {
            // O PDF pode estar protegido, malformado ou usar recursos que o leitor não suporta.
            return null;
        }
    }
}
