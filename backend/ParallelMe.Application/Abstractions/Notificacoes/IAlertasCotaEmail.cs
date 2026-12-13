namespace ParallelMe.Application.Abstractions.Notificacoes;

public sealed record PreferenciaAlertaCotaEmail(string Tipo, bool HabilitadoNoSistema, bool Inscrito);

public interface IAlertasCotaEmail
{
    Task<IReadOnlyList<PreferenciaAlertaCotaEmail>> ConsultarAsync(Guid usuario, CancellationToken ct);
    Task<IReadOnlyList<PreferenciaAlertaCotaEmail>> AlterarAsync(Guid usuario, bool inscrever, CancellationToken ct);
}
