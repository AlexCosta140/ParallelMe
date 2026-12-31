using ParallelMe.Application.DTOs.Admin;

namespace ParallelMe.Application.Abstractions.Admin;

public enum StatusCatalogoComercial { Sucesso, Proibido, NaoEncontrado, Invalido, Conflito }

public sealed record ResultadoCatalogo<T>(StatusCatalogoComercial Status, T? Dados = default);

public interface ICatalogoComercialAdministrativo
{
    Task<ResultadoCatalogo<IReadOnlyList<PlanoAdministrativo>>> PlanosAsync(Guid operador, CancellationToken ct);
    Task<ResultadoCatalogo<PlanoAdministrativo>> PlanoAsync(Guid operador, Guid id, CancellationToken ct);
    Task<ResultadoCatalogo<PlanoAdministrativo>> EditarPlanoAsync(Guid operador, Guid id, EditarPlanoComercial dados, CancellationToken ct);
    Task<ResultadoCatalogo<PlanoAdministrativo>> AlterarVendaAsync(Guid operador, Guid id, AlterarVendaPlano dados, CancellationToken ct);
    Task<ResultadoCatalogo<IReadOnlyList<PacoteCreditoAdministrativo>>> CreditosAsync(Guid operador, Guid? id, int pagina, CancellationToken ct);
    Task<ResultadoCatalogo<PacoteCreditoAdministrativo>> SalvarCreditosAsync(Guid operador, Guid? id, DadosPacoteCredito dados, CancellationToken ct);
    Task<ResultadoCatalogo<IReadOnlyList<PacoteEspacoAdministrativo>>> EspacoAsync(Guid operador, int? id, int pagina, CancellationToken ct);
    Task<ResultadoCatalogo<PacoteEspacoAdministrativo>> CriarEspacoAsync(Guid operador, CriarPacoteEspaco dados, CancellationToken ct);
    Task<ResultadoCatalogo<PacoteEspacoAdministrativo>> EditarEspacoAsync(Guid operador, int id, EditarPacoteEspaco dados, CancellationToken ct);
}
