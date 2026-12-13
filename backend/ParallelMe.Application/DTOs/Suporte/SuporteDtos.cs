using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Suporte;

public sealed record CategoriaSuporte(short CategoriaSuporteId, string Codigo, string Nome, string? Descricao);
public sealed record ArtigoResumo(string Slug, string TipoConteudo, string Titulo, string? Resumo);
public sealed record ArtigoPublicado(string Slug, string TipoConteudo, string Titulo, string? Resumo, string Conteudo);
public sealed record ChamadoResumo(Guid ChamadoId, long NumeroProtocolo, string Status,
    string Assunto, DateTime DataAtualizacao);
public sealed record ChamadoDetalhe(Guid ChamadoId, long NumeroProtocolo, string Status,
    string Assunto, string DescricaoInicial, short CategoriaSuporteId, DateTime DataCriacao, DateTime DataAtualizacao);
public sealed record MensagemChamado(Guid MensagemChamadoId, string TipoAutor, string Mensagem, DateTime DataCriacao);
public sealed record EventoChamado(string TipoEvento, string? StatusAnterior, string? StatusNovo, DateTime DataEvento);

public sealed class AbrirChamadoRequest
{
    [Range(1, short.MaxValue)]
    public short CategoriaSuporteId { get; init; }

    [Required, StringLength(200)]
    public string Assunto { get; init; } = "";

    [Required, StringLength(4000)]
    public string Descricao { get; init; } = "";
}

public sealed class ResponderChamadoRequest
{
    [Required, StringLength(6000)]
    public string Mensagem { get; init; } = "";
}

public enum ResultadoMensagemChamado { Sucesso, NaoEncontrado, Finalizado }
