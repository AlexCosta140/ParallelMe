using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ParallelMe.Application.Services.Vidas;

public static partial class InterpretadorPesquisaVida
{
    private static readonly HashSet<string> PalavrasComuns = new(
        """
        a ao aos aquela aquelas aquele aqueles aquilo as ate atraves bem cada com como contra da das de
        dela delas dele deles dentro desde dessa dessas desse desses desta destas deste destes dia dias do dos
        e ela elas ele eles em entre era essa essas esse esses esta estas este estes eu foi foram fosse fui ha fiz fizemos fazia esteja estou estava
        isso isto ja la me meu meus minha minhas na nas nem nos nossa nossas nosso nossos num numa no
        o os ou para pela pelas pelo pelos por porque qual quais quando quanto quantos quantas que quem
        se sem ser seu seus sua suas sobre sob sao so tem tinha teve tenho ter toda todas todo todos um uma
        voce voces onde muito muita alguns algumas algum alguma quero queria gostaria pode poderia favor
        buscar busque pesquisar pesquise mostra mostre encontrar encontre diga conta conte sei saber resuma resumo
        lembro lembrei lembre lembrome anote anotei anotacao anotacoes registrei registrado registrada
        registro registros escrevi escrito escritos relatei salvo salvei salvos aconteceu aconteceram
        ocorreu ocorreram acontecimento acontecimentos evento eventos houve
        consta existe existem algo alguma coisa qual ultimo ultima ultimos ultimas nessa nesta vida realidade
        historia historias memoria memorias conversas conversa nessa nesse nesta neste naquele naquela
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    private sealed record Conceito(string Nome, string[] Raizes);

    // O radical é procurado no início da palavra. Cada conceito vale um único
    // grupo na ordenação, ainda que a pergunta mencione várias de suas formas.
    private static readonly Conceito[] Conceitos =
    [
        new("viagens", ["viag", "viaj", "turism", "passeio"]),
        new("mudanças", ["mudanc", "mudou", "mudei", "mudar", "mudamos"]),
        new("trabalho", ["trabalh", "empreg", "profiss", "carreir"]),
        new("estudos", ["estud", "graduac", "faculdad", "universidad"]),
        new("aprendizados", ["aprend", "licao", "licoes", "ensin"]),
        new("casamento", ["casament", "casei", "casou", "casar", "matrimon"]),
        new("família", ["famili", "parent", "familiar"]),
        new("infância", ["infanc", "crianc", "menin"]),
        new("moradia", ["morad", "morav", "moramos", "morei", "residenc"]),
        new("projetos", ["projet", "iniciativ", "empreend"]),
        new("conquistas", ["conquist", "realizac", "alcanc"]),
        new("decisões", ["decis", "decid", "escolh", "opcao", "opcoes"]),
        new("começos", ["comec", "iniciei", "iniciou", "iniciar", "inicio"]),
    ];

    private static readonly string[] Meses =
    [
        "janeiro", "fevereiro", "marco", "abril", "maio", "junho",
        "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"
    ];

    public static ConsultaPesquisaVida? Interpretar(string pergunta, DateOnly referencia)
    {
        var texto = Normalizar(pergunta);
        var recorte = LerPeriodo(ref texto, referencia);
        if (recorte.Invalido)
            return null;

        var palavras = Palavra().Matches(texto).Select(m => m.Value).ToArray();
        var historia = palavras.Any(p => p is "historia" or "historias");
        var memoria = palavras.Any(p => p is "memoria" or "memorias");
        var tipo = (historia, memoria) switch
        {
            (true, false) => "historia",
            (false, true) => "memoria",
            _ => null
        };

        var grupos = new HashSet<string>(StringComparer.Ordinal);
        var termos = new List<TermoPesquisaVida>();
        foreach (var palavra in palavras)
        {
            if (palavra.Length < 2 || PalavraComum(palavra))
                continue;

            var singular = Singular(palavra);
            var conceito = Conceitos.FirstOrDefault(c => c.Raizes.Any(r => palavra.StartsWith(r, StringComparison.Ordinal)));
            var grupo = conceito?.Nome ?? singular;
            var novoGrupo = grupos.Add(grupo);
            if (!novoGrupo)
                continue;

            var numero = grupos.Count;
            termos.Add(new(numero, CriarPadrao(palavra, prefixo: false), 6));
            if (singular != palavra)
                termos.Add(new(numero, CriarPadrao(singular, prefixo: false), 5));
            if (conceito is not null)
            {
                termos.AddRange(conceito.Raizes.Select(raiz =>
                    new TermoPesquisaVida(numero, CriarPadrao(raiz, prefixo: true),
                        palavra.StartsWith(raiz, StringComparison.Ordinal) ? 5 : 3)));
            }
            else if (palavra == singular && palavra.Length >= 4 && char.IsAsciiLetter(palavra[^1]))
            {
                termos.Add(new(numero, CriarPadrao(Plural(singular), prefixo: false), 4));
            }
            if (numero == 10)
                break;
        }

        if (grupos.Count == 0 && recorte.De is null && recorte.Ate is null && tipo is null)
            return null;
        var minimo = (grupos.Count + 1) / 2;
        return new(tipo, recorte.De, recorte.Ate, minimo, termos);
    }

    private static bool PalavraComum(string palavra) => PalavrasComuns.Contains(palavra) ||
        palavra.All(char.IsAsciiDigit) && palavra.Length is < 2 or > 8;

    private static string CriarPadrao(string termo, bool prefixo) =>
        prefixo ? $"%[^0-9a-z]{termo}%" : $"%[^0-9a-z]{termo}[^0-9a-z]%";

    private static string Singular(string palavra) => palavra.Length >= 5
        ? palavra switch
        {
            _ when palavra.EndsWith("oes", StringComparison.Ordinal) => palavra[..^3] + "ao",
            _ when palavra.EndsWith("ais", StringComparison.Ordinal) => palavra[..^3] + "al",
            _ when palavra.EndsWith("is", StringComparison.Ordinal) => palavra,
            _ when palavra.EndsWith('s') && "aeou".Contains(palavra[^2]) => palavra[..^1],
            _ => palavra
        }
        : palavra;

    private static string Plural(string palavra) => palavra switch
    {
        _ when palavra.EndsWith("ao", StringComparison.Ordinal) => palavra[..^2] + "oes",
        _ when palavra.EndsWith("al", StringComparison.Ordinal) => palavra[..^2] + "ais",
        _ when palavra.EndsWith('s') => palavra,
        _ => palavra + "s"
    };

    private static string Normalizar(string texto)
    {
        var resultado = new StringBuilder(texto.Length);
        // Enumerar escalares também lida com caracteres inválidos em JSON antigo.
        var valido = string.Concat(texto.EnumerateRunes().Select(r => r.ToString()));
        foreach (var caractere in valido.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) != UnicodeCategory.NonSpacingMark)
                resultado.Append(char.ToLowerInvariant(caractere));
        return resultado.ToString();
    }

    private static (DateOnly? De, DateOnly? Ate, bool Invalido) LerPeriodo(ref string texto, DateOnly hoje)
    {
        if (Retirar(IntervaloAnos(), ref texto) is { } faixa)
        {
            var primeiro = int.Parse(faixa.Groups[1].Value, CultureInfo.InvariantCulture);
            var ultimo = int.Parse(faixa.Groups[2].Value, CultureInfo.InvariantCulture);
            return primeiro <= ultimo ? (new(primeiro, 1, 1), new(ultimo, 12, 31), false) : (null, null, true);
        }

        if (Retirar(DataCompleta(), ref texto) is { } data)
        {
            return DateOnly.TryParseExact(data.Value, ["d/M/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var dia) ? (dia, dia, false) : (null, null, true);
        }

        if (Retirar(MesNome(), ref texto) is { } mes)
        {
            var ano = mes.Groups["ano"].Success
                ? int.Parse(mes.Groups["ano"].Value, CultureInfo.InvariantCulture)
                : hoje.Year;
            return LimitesMes(new(ano, Array.IndexOf(Meses, mes.Groups["mes"].Value) + 1, 1));
        }

        if (Retirar(PeriodoRelativo(), ref texto) is { } relativo)
        {
            var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
            var segunda = hoje.AddDays(-((int)hoje.DayOfWeek + 6) % 7);
            return relativo.Value switch
            {
                "ontem" => (hoje.AddDays(-1), hoje.AddDays(-1), false),
                "hoje" => (hoje, hoje, false),
                "semana passada" => (segunda.AddDays(-7), segunda.AddDays(-1), false),
                "esta semana" or "nesta semana" => (segunda, segunda.AddDays(6), false),
                "mes passado" => LimitesMes(mesAtual.AddMonths(-1)),
                "este mes" or "neste mes" => LimitesMes(mesAtual),
                "ano passado" => (new(hoje.Year - 1, 1, 1), new(hoje.Year - 1, 12, 31), false),
                _ => (new(hoje.Year, 1, 1), new(hoje.Year, 12, 31), false)
            };
        }

        if (Retirar(LimiteAno(), ref texto) is { } limite)
        {
            var ano = int.Parse(limite.Groups[2].Value, CultureInfo.InvariantCulture);
            return limite.Groups[1].Value switch
            {
                "desde" => (new(ano, 1, 1), null, false),
                "depois de" => (new(ano + 1, 1, 1), null, false),
                "antes de" => (null, new(ano - 1, 12, 31), false),
                _ => (null, new(ano, 12, 31), false)
            };
        }

        if (Retirar(Ano(), ref texto) is { } anoIsolado)
        {
            var ano = int.Parse(anoIsolado.Groups[1].Value, CultureInfo.InvariantCulture);
            return (new(ano, 1, 1), new(ano, 12, 31), false);
        }
        return (null, null, false);
    }

    private static (DateOnly, DateOnly, bool) LimitesMes(DateOnly inicio) =>
        (inicio, new(inicio.Year, inicio.Month, DateTime.DaysInMonth(inicio.Year, inicio.Month)), false);

    private static Match? Retirar(Regex expressao, ref string texto)
    {
        var encontrado = expressao.Match(texto);
        if (!encontrado.Success)
            return null;
        texto = texto.Remove(encontrado.Index, encontrado.Length).Insert(encontrado.Index, " ");
        return encontrado;
    }

    [GeneratedRegex(@"\b[a-z0-9]+\b", RegexOptions.CultureInvariant)]
    private static partial Regex Palavra();

    [GeneratedRegex(@"\b(?:de|entre)\s+((?:19|20)\d{2})\s+(?:a|ate|e)\s+((?:19|20)\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex IntervaloAnos();

    [GeneratedRegex(@"\b(?:\d{1,2}/\d{1,2}/(?:19|20)\d{2}|(?:19|20)\d{2}-\d{2}-\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex DataCompleta();

    [GeneratedRegex(@"\b(?:(?:em|no mes de)\s+(?<mes>janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)(?:\s+de\s+(?<ano>(?:19|20)\d{2}))?|(?<mes>janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)\s+de\s+(?<ano>(?:19|20)\d{2}))\b", RegexOptions.CultureInvariant)]
    private static partial Regex MesNome();

    [GeneratedRegex(@"\b(?:hoje|ontem|semana passada|(?:n?esta) semana|mes passado|(?:n?este) mes|ano passado|(?:n?este) ano)\b", RegexOptions.CultureInvariant)]
    private static partial Regex PeriodoRelativo();

    [GeneratedRegex(@"\b(desde|depois de|antes de|ate)\s+((?:19|20)\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex LimiteAno();

    [GeneratedRegex(@"\b(?:(?:em|ano de)\s+)?((?:19|20)\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex Ano();
}

public sealed record TermoPesquisaVida(int Grupo, string Padrao, int Peso);

public sealed record ConsultaPesquisaVida(string? Tipo, DateOnly? De, DateOnly? Ate,
    int MinimoGrupos, IReadOnlyList<TermoPesquisaVida> Termos);
