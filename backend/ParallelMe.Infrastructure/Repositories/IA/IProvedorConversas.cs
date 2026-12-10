namespace ParallelMe.Infrastructure.Repositories.IA;

public interface IProvedorConversas
{
    string Codigo { get; }
    bool Disponivel { get; }

    Task<TextoGerado> GerarAsync(string modelo, int maxTokens, IReadOnlyList<TurnoConversa> historico,
        string memorias, string mensagem, bool sugerirTitulo, EstiloConversa? estilo, CancellationToken ct);
}
