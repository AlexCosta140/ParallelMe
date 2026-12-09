using ParallelMe.Application.Abstractions.Seguranca;
namespace ParallelMe.Application.DTOs.Seguranca;

public sealed record CredencialHistorico(string Hash, string Algoritmo, string? Parametros,
    DateTime UltimaAlteracao, DateTime? Alteracao, bool ExigirTroca) { public override string ToString() => nameof(CredencialHistorico); }
public sealed record SenhaAnterior(long Id, string Hash, string Algoritmo, string? Parametros, DateTime Registro) { public override string ToString() => nameof(SenhaAnterior); }
public sealed record HistoricoSenhaDados(Guid UsuarioId, CredencialHistorico Credencial, IReadOnlyList<SenhaAnterior> Anteriores);
public sealed record AlteracaoSenhaPreparada(HistoricoSenhaDados Original, PasswordHashResult NovoHash, int Limite) { public override string ToString() => nameof(AlteracaoSenhaPreparada); }
