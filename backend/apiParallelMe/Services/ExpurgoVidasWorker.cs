using ParallelMe.Infrastructure.Repositories.Vidas;

namespace apiParallelMe.Services;

public sealed class ExpurgoVidasWorker(IServiceScopeFactory scopes, ILogger<ExpurgoVidasWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var intervalo = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var expurgos = scope.ServiceProvider.GetRequiredService<ExpurgoVidas>();
                foreach (var vida in await expurgos.FilaAsync("APTO", 1, ct))
                {
                    try
                    {
                        await expurgos.ProcessarAsync(vida.VidaId, null, ct);
                    }
                    catch (Exception erro) when (!ct.IsCancellationRequested)
                    {
                        logger.LogError("Falha ao processar expurgo da vida {VidaId} ({Tipo}).", vida.VidaId, erro.GetType().Name);
                    }
                }
            }
            catch (Exception erro) when (!ct.IsCancellationRequested)
            {
                logger.LogError("Falha ao consultar a fila de expurgos ({Tipo}).", erro.GetType().Name);
            }
        } while (await intervalo.WaitForNextTickAsync(ct));
    }
}
