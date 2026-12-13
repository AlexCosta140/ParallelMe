using ParallelMe.Infrastructure.Repositories.Notificacoes;

namespace apiParallelMe.Services;

public sealed class EntregaPushWorker(IServiceScopeFactory scopes, ILogger<EntregaPushWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var intervalo = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await intervalo.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DispositivosPush>().ProcessarAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception erro)
            {
                logger.LogError("Falha no processamento de push ({Tipo}).", erro.GetType().Name);
            }
        }
    }
}
