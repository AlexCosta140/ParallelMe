using ParallelMe.Application.DTOs.Vidas;

namespace ParallelMe.Application.Abstractions.Admin;

public enum StatusCategoriaPadrao { Sucesso, Proibido, NaoEncontrado, Conflito }

public sealed record CategoriaPadrao(Guid CategoriaVidaId, string Nome, string? Descricao, string? Icone,
    string? Cor, short OrdemExibicao, bool Ativa, byte[] VersaoGestao);
public sealed record ResultadoCategoriaPadrao(StatusCategoriaPadrao Status, CategoriaPadrao? Categoria = null);

public interface ICategoriasPadraoVida
{
    Task<IReadOnlyList<CategoriaPadrao>?> ListarAsync(Guid operador, Guid? id, int pagina, CancellationToken ct);
    Task<ResultadoCategoriaPadrao> CriarAsync(Guid operador, CategoriaVidaRequest dados, CancellationToken ct);
    Task<ResultadoCategoriaPadrao> EditarAsync(Guid operador, Guid id, CategoriaVidaRequest dados,
        byte[] versao, CancellationToken ct);
    Task<ResultadoCategoriaPadrao> AlterarAtivacaoAsync(Guid operador, Guid id, bool ativa,
        byte[] versao, CancellationToken ct);
}
