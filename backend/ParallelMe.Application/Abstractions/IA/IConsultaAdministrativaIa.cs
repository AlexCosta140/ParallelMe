using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IConsultaAdministrativaIa
{
    Task<IReadOnlyList<ConfiguracaoIaAdministrativa>?> ListarAsync(Guid operador, string? plano, CancellationToken ct);
    Task<(ResultadoEdicaoIa Resultado, int Versao)> EditarAsync(Guid operador, string plano, string funcao,
        EditarConfiguracaoIa dados, CancellationToken ct);
    Task<IReadOnlyList<RevisaoConfiguracaoIa>?> HistoricoAsync(Guid operador, string plano, string funcao,
        int pagina, CancellationToken ct);
}
