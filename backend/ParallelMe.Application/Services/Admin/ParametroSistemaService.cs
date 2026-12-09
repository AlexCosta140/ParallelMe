using ParallelMe.Application.Abstractions.Admin;
using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Services.Admin;

public sealed class ParametroSistemaService(IParametroSistemaRepository repository) : IParametroSistemaService
{
    public async Task<ParametrosSistema> ObterObrigatoriosAsync(
        IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chaves);
        cancellationToken.ThrowIfCancellationRequested();
        var lista = chaves.Distinct(StringComparer.Ordinal).ToArray();
        if (lista.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 150))
            throw new ArgumentException("Chave inválida.", nameof(chaves));
        var dados = lista.Length == 0 ? Array.Empty<ParametroSistemaLeitura>() :
            await repository.ObterAsync(lista, cancellationToken);
        var resultado = new ParametrosSistema(dados);
        foreach (var chave in lista) resultado.ValidarObrigatorio(chave);
        return resultado;
    }
}
