using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Services;

public sealed class EncerramentoAssinaturasWorker(IServiceScopeFactory scopes,
    ILogger<EncerramentoAssinaturasWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var servico = scope.ServiceProvider.GetRequiredService<CancelamentoAssinatura>();
                foreach (var pendente in await servico.ListarVencidasAsync(stoppingToken))
                {
                    try
                    {
                        await servico.EncerrarAsync(pendente, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Falha ao encerrar assinatura {AssinaturaId}.", pendente.AssinaturaId);
                    }
                }
                var vagas = scope.ServiceProvider.GetRequiredService<ComprasVagasWeb>();
                foreach (var usuario in await vagas.ContasComExpiracaoAsync(stoppingToken))
                {
                    try
                    {
                        await vagas.ExpirarAsync(usuario, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Falha ao expirar vagas da conta {UsuarioId}.", usuario);
                    }
                }
                var appStore = scope.ServiceProvider.GetRequiredService<AssinaturasAppStore>();
                foreach (var vencida in await appStore.VencidasAsync(stoppingToken))
                {
                    try { await appStore.ExpirarAsync(vencida, stoppingToken); }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Falha ao encerrar assinatura da App Store {AssinaturaId}.", vencida.AssinaturaId);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao consultar assinaturas pré-pagas vencidas.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
