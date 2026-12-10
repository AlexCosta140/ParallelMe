using ParallelMe.Application.DTOs.IA;

namespace ParallelMe.Application.Abstractions.IA;

public interface IPersonalidadesIa
{
    Task<IReadOnlyList<PersonalidadeIaOpcao>?> CatalogoAsync(Guid usuario, CancellationToken ct);
    Task<(bool Acessivel, PersonalidadeIaEfetiva? Efetiva)> ConsultarAsync(Guid usuario, Guid? vida, Guid? conversa,
        CancellationToken ct);
    Task<ResultadoPersonalidadeIa> ConfigurarAsync(Guid usuario, Guid? vida, Guid? conversa,
        PersonalidadeIaRequest? dados, CancellationToken ct);
}
