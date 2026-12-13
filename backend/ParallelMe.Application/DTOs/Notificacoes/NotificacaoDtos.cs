namespace ParallelMe.Application.DTOs.Notificacoes;

public sealed record NotificacaoUsuario(Guid NotificacaoId, string Tipo, string Titulo, string Mensagem,
    string Prioridade, string? EntidadeTipo, Guid? EntidadeId, bool Lida, DateTime? DataLeitura,
    bool Arquivada, DateTime DataCriacao);
