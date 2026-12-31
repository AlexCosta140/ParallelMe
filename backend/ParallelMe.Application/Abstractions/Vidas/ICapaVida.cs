namespace ParallelMe.Application.Abstractions.Vidas;

public sealed record OrigemCapaVida(Guid HistoriaId, Guid ArquivoId);
public sealed record ConteudoCapaVida(string TipoMime, byte[] Conteudo);
public enum ResultadoCapaVida { Sucesso, NaoEncontrada, Proibida, VersaoDesatualizada, ImagemInvalida }

public interface ICapaVida
{
    Task<ConteudoCapaVida?> ObterCapaVidaAsync(Guid usuario, Guid vida, CancellationToken ct);
    Task<ResultadoCapaVida> AlterarCapaVidaAsync(Guid usuario, Guid vida, OrigemCapaVida? origem,
        byte[] versaoRegistro, CancellationToken ct);
}
