using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Services;

public sealed class ExpurgoAnexosHistoriaWorker(IServiceScopeFactory scopes,
    ILogger<ExpurgoAnexosHistoriaWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var expurgo = scope.ServiceProvider.GetRequiredService<ExpurgoAnexosHistoria>();
                foreach (var item in await expurgo.ListarVencidosAsync(stoppingToken))
                {
                    try
                    {
                        await expurgo.ExpurgarAsync(item, stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Falha ao expurgar o anexo {ArquivoId}.", item.ArquivoId);
                    }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao consultar anexos vencidos na lixeira.");
            }
        }
    }
}
