using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Suporte;

public sealed record ChamadoAtendimento(Guid ChamadoId, long NumeroProtocolo, string Status,
    Guid UsuarioSolicitanteId, string Assunto, string DescricaoInicial, DateTime DataAtualizacao);

public sealed record MensagemAtendimento(Guid MensagemChamadoId, Guid AutorUsuarioId, string TipoAutor,
    string Mensagem, bool NotaInterna, DateTime DataCriacao);

public sealed class AtenderChamadoRequest
{
    [StringLength(6000)]
    public string? Mensagem { get; init; }

    public bool NotaInterna { get; init; }

    [RegularExpression("^(EM_ATENDIMENTO|AGUARDANDO_USUARIO|RESOLVIDO|ENCERRADO)$")]
    public string? NovoStatus { get; init; }
}

public enum ResultadoAtendimento { Sucesso, Proibido, NaoEncontrado, TransicaoInvalida }
