using ParallelMe.Infrastructure.Repositories.Usuarios;

namespace apiParallelMe.Services;

public sealed class ConfirmacaoEmailWorker(IServiceScopeFactory scopes, ILogger<ConfirmacaoEmailWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<EntregaConfirmacaoEmail>().ProcessarAsync(stoppingToken))
                    continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Falha no processamento da fila de confirmação. Tipo {Tipo}", ex.GetType().Name);
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}
