using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.IA;

public sealed class TituloConversaRequest
{
    [StringLength(200)]
    public string? Titulo { get; init; }
}

public sealed class CompartilharConversaRequest
{
    [Range(1, 2)]
    public byte Modo { get; init; }

    // Lista vazia compartilha com todos os participantes ativos.
    [Required, MaxLength(50)]
    public Guid[] Destinatarios { get; init; } = [];
}

public sealed record ConversaAcessivel(Guid ConversaId, Guid? CompartilhamentoId, string? Titulo,
    Guid IniciadaPorUsuarioId, byte Modo, byte StatusConversa, DateTime DataReferencia, bool Favorita = false, Guid? PastaId = null, string? TituloSugerido = null, Guid? CategoriaId = null);
public sealed record MensagemConversa(Guid MensagemId, long NumeroSequencial, byte Papel,
    string Conteudo, DateTime DataCriacao, Guid? RespostaOriginalId = null, string? AnexoNome = null);
public sealed record AnexoConversaItem(Guid MensagemId, string Nome, string TipoMime,
    long TamanhoBytes, long NumeroSequencial, DateTime DataCriacao);
public sealed record AnexoConversaDownload(string Nome, byte[] Conteudo);
public sealed record ResumoPesquisaVida(long Historias, long Memorias, long Conversas);
public sealed record ResultadoPesquisaVida(Guid Id, Guid? CompartilhamentoId, string Tipo, string? Titulo,
    Guid? CategoriaId, DateTime DataReferencia);
public sealed record PontoConversaPesquisa(ConversaAcessivel Conversa, Guid? MensagemId, long? NumeroSequencial);
public enum OperacaoConversa { Sucesso, NaoEncontrada, Proibida, DestinatariosInvalidos, NomePastaEmUso, CategoriaInvalida }

public sealed record MemoriaUtilizadaResposta(Guid MemoriaId, string TituloMemoriaUtilizada,
    int? VersaoMemoriaUtilizada, DateTime DataUtilizacao);

public sealed record MemoriaBloqueadaConversa(Guid MemoriaId, string Titulo, DateTime DataExclusao);

public sealed record MemoriaDisponivelConversa(Guid MemoriaId, string Titulo, byte Importancia);

public sealed record PastaConversa(Guid PastaId, string Nome);

public sealed class NomePastaConversaRequest
{
    [Required, StringLength(100)]
    public string Nome { get; init; } = "";
}

public sealed record MoverConversaRequest(Guid PastaId);

public sealed record CategoriaConversaRequest(Guid CategoriaId);

public sealed record ResumoConversa(int MensagensAnalisadas, bool TemMensagensAnteriores,
    IReadOnlyList<TrechoResumoConversa> Trechos);

public sealed record TrechoResumoConversa(Guid MensagemId, long NumeroSequencial, byte Papel, string Conteudo);
