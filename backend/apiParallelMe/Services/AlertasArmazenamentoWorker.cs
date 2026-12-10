using ParallelMe.Infrastructure.Repositories.Comercial;

namespace apiParallelMe.Services;

public sealed class AlertasArmazenamentoWorker(IServiceScopeFactory scopes,
    ILogger<AlertasArmazenamentoWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var alertas = scope.ServiceProvider.GetRequiredService<AlertasArmazenamento>();
                await alertas.ProcessarAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao processar alertas de cota de armazenamento.");
            }
        }
    }
}
