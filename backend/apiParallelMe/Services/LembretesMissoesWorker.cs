using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Services;

public sealed class LembretesMissoesWorker(IServiceScopeFactory escopos, ILogger<LembretesMissoesWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var escopo = escopos.CreateAsyncScope();
                var lembretes = escopo.ServiceProvider.GetRequiredService<LembretesMissoes>();
                foreach (var item in await lembretes.VencidosAsync(ct))
                {
                    try { await lembretes.ProcessarAsync(item, ct); }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Falha ao processar lembrete {LembreteId}.", item.LembreteId);
                    }
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao consultar lembretes de missões.");
            }
        }
    }
}
