using ParallelMe.Application.DTOs.Suporte;

namespace ParallelMe.Application.Abstractions.Suporte;

public interface ISuporteUsuario
{
    Task<IReadOnlyList<CategoriaSuporte>> CategoriasAsync(CancellationToken ct);
    Task<IReadOnlyList<ArtigoResumo>> ArtigosAsync(short? categoria, int pagina, CancellationToken ct);
    Task<ArtigoPublicado?> ObterArtigoAsync(string slug, CancellationToken ct);
    Task<IReadOnlyList<ChamadoResumo>> ListarAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<ChamadoDetalhe?> ObterAsync(Guid usuario, Guid chamado, CancellationToken ct);
    Task<Guid?> AbrirAsync(Guid usuario, AbrirChamadoRequest dados, CancellationToken ct);
    Task<IReadOnlyList<MensagemChamado>?> MensagensAsync(Guid usuario, Guid chamado, int pagina, CancellationToken ct);
    Task<IReadOnlyList<EventoChamado>?> HistoricoAsync(Guid usuario, Guid chamado, int pagina, CancellationToken ct);
    Task<ResultadoMensagemChamado> ResponderAsync(Guid usuario, Guid chamado, string mensagem, CancellationToken ct);
}
