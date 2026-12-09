using System.Globalization;
using System.Text.Json;
using ParallelMe.Application.Exceptions;

namespace ParallelMe.Application.DTOs.Admin;

public sealed class ParametrosSistema
{
    private readonly Dictionary<string, ParametroSistemaLeitura> _dados = new(StringComparer.Ordinal);

    public ParametrosSistema(IEnumerable<ParametroSistemaLeitura> dados)
    {
        foreach (var item in dados)
            if (!_dados.TryAdd(item.Chave, item))
                throw Erro(item.Chave);
    }

    public void ValidarObrigatorio(string chave)
    {
        if (!_dados.TryGetValue(chave, out var p) || !p.Ativo || p.Valor is null)
            throw Erro(chave);
    }

    private string Ler(string chave, string tipo)
    {
        ValidarObrigatorio(chave);
        var p = _dados[chave];
        if (p.TipoValor != tipo) throw Erro(chave);
        return p.Valor!;
    }

    public int ObterInteiro(string chave) => int.TryParse(Ler(chave, "INTEIRO"),
        NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) ? v : throw Erro(chave);
    public decimal ObterDecimal(string chave) => decimal.TryParse(Ler(chave, "DECIMAL"),
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : throw Erro(chave);
    public bool ObterBooleano(string chave) => Ler(chave, "BOOLEANO") switch
    {
        "true" => true, "false" => false, _ => throw Erro(chave)
    };
    public string ObterTexto(string chave) => Ler(chave, "TEXTO");
    public DateOnly ObterData(string chave) => DateOnly.TryParseExact(Ler(chave, "DATA"),
        "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) ? v : throw Erro(chave);
    public JsonElement ObterJson(string chave)
    {
        try
        {
            using var doc = JsonDocument.Parse(Ler(chave, "JSON"));
            return doc.RootElement.Clone();
        }
        catch (JsonException) { throw Erro(chave); }
    }
    private static ParametroSistemaIndisponivelException Erro(string chave) =>
        new($"Parâmetro obrigatório ausente ou inválido: {chave}.");
}
