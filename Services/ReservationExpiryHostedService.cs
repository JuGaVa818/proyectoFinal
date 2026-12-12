using Microsoft.Extensions.Hosting;

namespace MiPulperiaDeBarrio.Services;

public sealed class ReservationExpiryHostedService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<ReservationExpiryHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = configuration.GetValue("ReservationExpiry:IntervalSeconds", 60);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
                await inventory.ExpireAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "No se pudieron cancelar reservas vencidas.");
            }
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(intervalSeconds, 5)), stoppingToken);
        }
    }
}
