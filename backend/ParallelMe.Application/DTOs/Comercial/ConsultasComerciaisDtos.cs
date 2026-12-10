namespace ParallelMe.Application.DTOs.Comercial;

public sealed record PlanoCatalogo(Guid PlanoId, string CodigoPlano, string Nome, string? Descricao, decimal? ValorMensal,
    string Moeda, short QuantidadeVidasIncluidas, bool DisponivelParaVenda, long? FranquiaCreditos, long? CotaArmazenamentoBytes);

public sealed record PacoteCreditosCatalogo(Guid PacoteCreditoId, string Nome, string? Descricao,
    long QuantidadeCreditos, decimal Valor, string Moeda);

public sealed record PacoteArmazenamentoCatalogo(int PacoteEspacoId, string Codigo, string Nome,
    string? Descricao, long EspacoBytes, decimal ValorMensal);

public sealed record AssinaturaUsuario(Guid AssinaturaId, string CodigoPlano, string NomePlano, string Status,
    DateTime DataContratacao, DateTime? DataInicioVigencia, DateTime? DataFimPeriodoAtual,
    DateTime? DataFimToleranciaPagamento, bool RenovacaoAutomatica, bool CancelamentoAgendado,
    DateTime? DataCancelamentoEfetivo);

public sealed record SaldoCreditosUsuario(Guid? CicloCreditoId, DateTime? InicioCiclo, DateTime? FimCiclo,
    long CreditosConcedidos, long CreditosMensaisRestantes, long CreditosAdicionais);

public sealed record ConsumoCreditosUsuario(Guid OperacaoId, string Status, long CreditosReservados,
    long? CreditosConsumidos, DateTime DataInicio, DateTime? DataConclusao);

public sealed record CotaArmazenamentoUsuario(DateTime InicioCiclo, DateTime FimCiclo, long CotaPlanoBytes,
    long CotaAdicionalBytes, long EspacoUtilizadoBytes, long EspacoReservadoBytes);

public sealed record PagamentoUsuario(Guid TransacaoId, string TipoOrigem, string StatusTransacao,
    decimal Valor, string Moeda, DateTime DataCriacao, DateTime? DataConfirmacao);
