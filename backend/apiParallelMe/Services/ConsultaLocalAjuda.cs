using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ParallelMe.Application.DTOs.Suporte;

namespace apiParallelMe.Services;

internal sealed record TrechoAjuda(string Slug, string Titulo, string Trecho);

internal static class ConsultaLocalAjuda
{
    private const int LimiteTrecho = 700;
    private static readonly HashSet<string> PalavrasComuns = new(StringComparer.Ordinal)
    {
        "ainda", "aqui", "como", "com", "conseguir", "consigo", "dessa", "desse", "dia",
        "dos", "das", "ela", "ele", "essa", "esse", "esta", "este", "isso", "mais", "meu", "minha",
        "muito", "nao", "nos", "onde", "para", "pode", "posso", "qual", "quais", "quando",
        "que", "queria", "quero", "sem", "sobre", "somente", "tambem", "tem", "uma", "umas", "voce"
    };

    public static HashSet<string> Termos(string pergunta) =>
        Palavras(pergunta).Where(p => !PalavrasComuns.Contains(p))
            .Distinct(StringComparer.Ordinal).Take(12).ToHashSet(StringComparer.Ordinal);

    public static List<TrechoAjuda> Responder(IEnumerable<ArtigoPublicado> artigos, HashSet<string> termos, CancellationToken ct)
    {
        var fontes = new List<(int Pontos, TrechoAjuda Fonte)>();
        foreach (var artigo in artigos.DistinctBy(a => a.Slug))
        {
            ct.ThrowIfCancellationRequested();
            var palavrasTitulo = Palavras(artigo.Titulo).Where(termos.Contains).ToHashSet(StringComparer.Ordinal);
            var minimo = termos.Count >= 4 ? 2 : 1;
            string? melhor = null;
            var pontosMelhor = 0;
            foreach (var trecho in Trechos(artigo.Conteudo))
            {
                ct.ThrowIfCancellationRequested();
                var palavrasTrecho = Palavras(trecho).Where(termos.Contains).ToHashSet(StringComparer.Ordinal);
                if (palavrasTrecho.Count == 0 || palavrasTrecho.Union(palavrasTitulo).Count() < minimo)
                    continue;

                var pontos = palavrasTrecho.Count * 3 + palavrasTitulo.Count;
                if (pontos <= pontosMelhor)
                    continue;
                pontosMelhor = pontos;
                melhor = trecho;
            }
            if (melhor is not null)
                fontes.Add((pontosMelhor, new(artigo.Slug, artigo.Titulo, melhor)));
        }

        return fontes.OrderByDescending(f => f.Pontos).Take(3).Select(f => f.Fonte).ToList();
    }

    private static IEnumerable<string> Palavras(string texto)
    {
        var normalizado = string.Concat(texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
            .ToLowerInvariant().Replace("e-mail", "email", StringComparison.Ordinal);

        return Regex.Matches(normalizado, @"[\p{L}\p{Nd}]{3,}")
            .Select(m => m.Value).Where(p => p.Length <= 48);
    }

    private static IEnumerable<string> Trechos(string conteudo)
    {
        foreach (var linha in conteudo.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            for (var i = 0; i < linha.Length; i += 420)
            {
                var inicio = char.IsLowSurrogate(linha[i]) ? i + 1 : i;
                var fim = Math.Min(linha.Length, inicio + LimiteTrecho);
                if (fim < linha.Length && char.IsHighSurrogate(linha[fim - 1]))
                    fim--;
                if (fim - inicio >= 15)
                    yield return linha[inicio..fim].Trim();
                if (fim == linha.Length)
                    break;
            }
        }
    }
}
