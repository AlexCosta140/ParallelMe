using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.Abstractions.Privacidade;

public sealed record PoliticaAdministrativa(Guid PoliticaPrivacidadeId, string TipoPolitica, string Codigo,
    string Versao, string Titulo, string Conteudo, byte[]? ConteudoHash, string? UrlPublica, bool Obrigatoria,
    bool Ativa, DateTime? DataPublicacao, DateTime? DataInicioVigencia, DateTime? DataFimVigencia,
    DateTime DataCriacao, byte[] VersaoGestao);

public sealed record ResumoPolitica(Guid PoliticaPrivacidadeId, string TipoPolitica, string Codigo, string Versao,
    string Titulo, bool Obrigatoria, bool Ativa, DateTime? DataPublicacao, byte[] VersaoGestao);

public sealed record EventoPolitica(long AuditoriaAdministrativaId, string Acao, Guid? AdministradorUsuarioId,
    string? DadosAnteriores, string? DadosNovos, DateTime DataEvento);

public sealed record CriarPolitica(
    [Required, RegularExpression("TERMOS_USO|PRIVACIDADE|COOKIES|CONSENTIMENTO|OUTRA")] string TipoPolitica,
    [Required, StringLength(80), RegularExpression("[A-Za-z0-9][A-Za-z0-9_.-]*")] string Codigo,
    [Required, StringLength(40)] string Versao,
    [Required] TextoPolitica Texto);

public sealed record TextoPolitica(
    [Required, StringLength(200)] string Titulo,
    [Required, StringLength(100000)] string Conteudo,
    [StringLength(2048)] string? UrlPublica,
    [Required] bool? Obrigatoria);

public sealed record EditarPolitica([Required] TextoPolitica Texto, [Required, Length(8, 8)] byte[] VersaoGestao);
public sealed record AlterarPublicacao([Required, Length(8, 8)] byte[] VersaoGestao);
public sealed record AceitarPolitica([Required, Length(32, 32)] byte[] ConteudoHash, [StringLength(40)] string? VersaoAplicativo);

public sealed record PoliticaParaAceite(Guid PoliticaPrivacidadeId, string TipoPolitica, string Codigo, string Versao,
    string Titulo, string Conteudo, string? UrlPublica, bool Obrigatoria, byte[] ConteudoHash);
public sealed record AceiteRegistrado(Guid PoliticaPrivacidadeId, string TipoPolitica, string Codigo, string Versao,
    string Titulo, bool Aceito, DateTime DataResposta, byte[]? TextoApresentadoHash);

public enum StatusPolitica { Sucesso, Proibido, NaoEncontrado, Invalido, Conflito }
public sealed record ResultadoPolitica<T>(StatusPolitica Status, T? Dados = default);

public interface IGestaoPoliticas
{
    Task<ResultadoPolitica<IReadOnlyList<ResumoPolitica>>> ListarAsync(Guid operador, string? codigo, int pagina, CancellationToken ct);
    Task<ResultadoPolitica<PoliticaAdministrativa>> ObterAsync(Guid operador, Guid id, CancellationToken ct);
    Task<ResultadoPolitica<IReadOnlyList<EventoPolitica>>> HistoricoAsync(Guid operador, Guid id, int pagina, CancellationToken ct);
    Task<ResultadoPolitica<PoliticaAdministrativa>> CriarAsync(Guid operador, CriarPolitica dados, CancellationToken ct);
    Task<ResultadoPolitica<PoliticaAdministrativa>> EditarAsync(Guid operador, Guid id, EditarPolitica dados, CancellationToken ct);
    Task<ResultadoPolitica<PoliticaAdministrativa>> PublicarAsync(Guid operador, Guid id, byte[] versao, CancellationToken ct);
    Task<ResultadoPolitica<PoliticaAdministrativa>> RetirarAsync(Guid operador, Guid id, byte[] versao, CancellationToken ct);
}

public interface IAceitesPoliticas
{
    Task<IReadOnlyList<PoliticaParaAceite>> PendentesAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<IReadOnlyList<AceiteRegistrado>> HistoricoAsync(Guid usuario, int pagina, CancellationToken ct);
    Task<StatusPolitica> AceitarAsync(Guid usuario, Guid politica, AceitarPolitica dados, CancellationToken ct);
}
