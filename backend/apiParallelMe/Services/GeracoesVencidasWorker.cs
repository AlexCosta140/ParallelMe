using ParallelMe.Infrastructure.Repositories.IA;

namespace apiParallelMe.Services;

public sealed class GeracoesVencidasWorker(IServiceScopeFactory scopes, ILogger<GeracoesVencidasWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var geracoes = scope.ServiceProvider.GetRequiredService<GeracaoConversas>();
                await geracoes.ExpirarSugestoesVidaAsync(stoppingToken);
                foreach (var pendente in await geracoes.ListarVencidasAsync(stoppingToken))
                {
                    try { await geracoes.EncerrarVencidaAsync(pendente, stoppingToken); }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning(ex, "Falha ao liberar a reserva da operação {OperacaoId}.", pendente.OperacaoId);
                    }
                }
                await scope.ServiceProvider.GetRequiredService<AvataresPrivados>().ExpirarAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Falha ao consultar reservas de IA vencidas.");
            }
        }
    }
}
