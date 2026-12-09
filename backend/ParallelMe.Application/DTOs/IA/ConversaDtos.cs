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
    Guid IniciadaPorUsuarioId, byte Modo, byte StatusConversa, DateTime DataReferencia);
public sealed record MensagemConversa(Guid MensagemId, long NumeroSequencial, byte Papel,
    string Conteudo, DateTime DataCriacao);
public sealed record ResultadoPesquisaVida(Guid Id, Guid? CompartilhamentoId, string Tipo, string? Titulo,
    Guid? CategoriaId, DateTime DataReferencia);
public enum OperacaoConversa { Sucesso, NaoEncontrada, Proibida, DestinatariosInvalidos }
