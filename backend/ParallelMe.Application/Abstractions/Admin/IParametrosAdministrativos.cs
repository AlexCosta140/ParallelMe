using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public interface IParametrosAdministrativos
{
    Task<IReadOnlyList<ParametroAdministrativo>?> ListarAsync(Guid operador, CancellationToken ct);
    Task<(ResultadoParametroAdministrativo Resultado, IReadOnlyList<RevisaoParametroAdministrativo> Revisoes)>
        HistoricoAsync(Guid operador, string chave, int pagina, CancellationToken ct);
    Task<ResultadoParametroAdministrativo> AtualizarAsync(Guid operador, string chave,
        AtualizarParametroAdministrativo dados, CancellationToken ct);
    Task<ResultadoParametroAdministrativo> RestaurarAsync(Guid operador, string chave, long auditoriaId,
        RestaurarParametroAdministrativo dados, CancellationToken ct);
}
