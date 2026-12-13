using System.Text;
using ParallelMe.Application.Abstractions.IA;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace apiParallelMe.Services;

internal static class DocumentoConversa
{
    private const int LimitePaginasPdf = 100;
    private const double Margem = 48;
    private const double AlturaLinha = 15;
    private static readonly Lazy<bool> FonteConfigurada = new(() =>
    {
        GlobalFontSettings.FontResolver ??= new FonteExportacao();
        return true;
    });

    internal static (byte[] Arquivo, string Mime)? Gerar(ConteudoExportacaoConversa conversa, string formato, CancellationToken ct)
    {
        if (formato == "pdf")
        {
            var pdf = GerarPdf(PorLinhas(conversa, false), ct);
            return pdf is null ? null : (pdf, "application/pdf");
        }
        var markdown = formato == "md";
        var texto = string.Join('\n', PorLinhas(conversa, markdown));
        return (Encoding.UTF8.GetBytes(texto), markdown ? "text/markdown; charset=utf-8" : "text/plain; charset=utf-8");
    }

    private static IEnumerable<string> PorLinhas(ConteudoExportacaoConversa conversa, bool markdown)
    {
        yield return markdown ? "# Conversa" : "Conversa";
        yield return "";
        if (!string.IsNullOrWhiteSpace(conversa.Titulo))
        {
            foreach (var linha in LinhasDoTexto(conversa.Titulo))
                yield return markdown ? "    " + linha : linha;
            yield return "";
        }

        foreach (var mensagem in conversa.Mensagens)
        {
            var papel = mensagem.Papel == 2 ? "Usuário" : "Assistente";
            var rotulo = FormattableString.Invariant($"{mensagem.NumeroSequencial}. {papel} · {mensagem.DataCriacao:yyyy-MM-dd HH:mm} UTC");
            yield return markdown ? "## " + rotulo : rotulo;
            yield return "";
            foreach (var linha in LinhasDoTexto(mensagem.Conteudo))
                yield return markdown ? "    " + linha : linha;
            yield return "";
        }
    }

    private static string[] LinhasDoTexto(string texto) => texto.ReplaceLineEndings("\n").Split('\n');

    private static byte[]? GerarPdf(IEnumerable<string> linhas, CancellationToken ct)
    {
        _ = FonteConfigurada.Value;
        using var documento = new PdfDocument();
        var fonte = new XFont(FonteExportacao.Familia, 10);
        using var medida = XGraphics.CreateMeasureContext(new XSize(600, 800), XGraphicsUnit.Point, XPageDirection.Downwards);
        XGraphics? grafico = null;
        PdfPage? pagina = null;
        double y = 0;
        try
        {
            foreach (var linha in linhas)
            {
                ct.ThrowIfCancellationRequested();
                pagina ??= documento.AddPage();
                grafico ??= XGraphics.FromPdfPage(pagina);
                if (y == 0)
                    y = Margem;

                var limpas = new string(linha.Select(c => c == '\t' || char.IsControl(c) ? ' ' : c).ToArray());
                foreach (var trecho in QuebrarLinha(limpas, medida, fonte, pagina.Width.Point - 2 * Margem))
                {
                    if (y > pagina.Height.Point - Margem)
                    {
                        if (documento.PageCount >= LimitePaginasPdf)
                            return null;
                        grafico.Dispose();
                        grafico = null;
                        pagina = documento.AddPage();
                        grafico = XGraphics.FromPdfPage(pagina);
                        y = Margem;
                    }

                    if (trecho.Length > 0)
                        grafico.DrawString(trecho, fonte, XBrushes.Black, new XPoint(Margem, y));
                    y += AlturaLinha;
                }
            }
        }
        finally
        {
            grafico?.Dispose();
        }

        using var buffer = new MemoryStream();
        documento.Save(buffer, false);
        return buffer.ToArray();
    }

    private static IEnumerable<string> QuebrarLinha(string linha, XGraphics grafico, XFont fonte, double largura)
    {
        if (linha.Length == 0)
        {
            yield return "";
            yield break;
        }

        for (var inicio = 0; inicio < linha.Length;)
        {
            var tamanho = Math.Min(160, linha.Length - inicio);
            while (tamanho > 2 && grafico.MeasureString(linha.Substring(inicio, tamanho), fonte).Width > largura)
                tamanho = Math.Max(2, tamanho * 3 / 4);

            if (inicio + tamanho < linha.Length)
            {
                var espaco = linha.LastIndexOf(' ', inicio + tamanho - 1, tamanho);
                if (espaco > inicio)
                    tamanho = espaco - inicio + 1;
                else if (tamanho > 1 && char.IsLowSurrogate(linha[inicio + tamanho]))
                    tamanho--;
            }

            yield return linha.Substring(inicio, tamanho).TrimEnd();
            inicio += tamanho;
        }
    }

    private sealed class FonteExportacao : IFontResolver
    {
        internal const string Familia = "DejaVu Sans";
        private const string Recurso = "apiParallelMe.Resources.Fonts.DejaVuSans.ttf";
        private static readonly Lazy<byte[]> Bytes = new(() =>
        {
            using var stream = typeof(DocumentoConversa).Assembly.GetManifestResourceStream(Recurso)
                ?? throw new InvalidOperationException("Fonte da exportação PDF indisponível.");
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        });

        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
            => string.Equals(familyName, Familia, StringComparison.OrdinalIgnoreCase) ? new(Familia) : null;

        public byte[]? GetFont(string faceName) => faceName == Familia ? Bytes.Value : null;
    }
}
