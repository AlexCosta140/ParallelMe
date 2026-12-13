using System.ComponentModel.DataAnnotations;

namespace ParallelMe.Application.DTOs.Privacidade;

public sealed class SolicitarDireitoRequest
{
    [Required, RegularExpression("^(CONFIRMACAO|ACESSO|CORRECAO|ANONIMIZACAO|ELIMINACAO|PORTABILIDADE|INFORMACAO_COMPARTILHAMENTO|REVOGACAO_CONSENTIMENTO|REVISAO_DECISAO|OUTRA)$")]
    public string Tipo { get; init; } = "";

    [StringLength(2000)]
    public string? Descricao { get; init; }

    [StringLength(1000)]
    public string? Escopo { get; init; }
}

public sealed record SolicitacaoTitular(Guid SolicitacaoPrivacidadeId, string Protocolo, string TipoSolicitacao,
    string StatusSolicitacao, string? DescricaoSolicitacao, string? EscopoSolicitacao, bool IdentidadeVerificada,
    DateTime DataRecebimento, DateTime? DataConclusao, string? RespostaTitular, string? MotivoIndeferimento, long? EventoComplementoId = null, string? PerguntaComplemento = null);

public sealed record ConsentimentoTitular(Guid ConsentimentoId, string Codigo, string Nome,
    string StatusConsentimento, string BaseLegal, string? VersaoAviso, DateTime? DataConcessao,
    DateTime? DataRevogacao, DateTime? DataExpiracao, bool Revogavel);

public enum ResultadoDireito { Sucesso, NaoEncontrado, Conflito }
