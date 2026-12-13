using ParallelMe.Infrastructure.Repositories.Armazenamento;

namespace apiParallelMe.Services;

public sealed class ObjetosPrivadosWorker(IServiceScopeFactory scopes, ILogger<ObjetosPrivadosWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                limite.CancelAfter(TimeSpan.FromSeconds(25));
                await scope.ServiceProvider.GetRequiredService<MigracaoObjetosPrivados>().ProcessarAsync(limite.Token);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Armazenamento privado temporariamente indisponível. Tipo {Tipo}", ex.GetType().Name);
            }
        }
    }
}
