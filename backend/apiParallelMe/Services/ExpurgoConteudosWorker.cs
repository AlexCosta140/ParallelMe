using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Services;

public sealed class ExpurgoConteudosWorker(IServiceScopeFactory scopes, ILogger<ExpurgoConteudosWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var expurgo = scope.ServiceProvider.GetRequiredService<ExpurgoConteudos>();
                await expurgo.ProcessarAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao expurgar histórias e memórias vencidas na lixeira.");
            }
        }
    }
}
