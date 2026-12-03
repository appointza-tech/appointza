namespace appointza.Services;

public sealed class HospitalityNoShowWorker(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<HospitalityNoShowWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = serviceScopeFactory.CreateScope();
                var roomService = scope.ServiceProvider.GetRequiredService<OrganisationRoomService>();
                var updated = await roomService.MarkPastStaysNoShow();
                if (updated > 0)
                    logger.LogInformation("Recorded {Count} no-show stay events.", updated);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to mark past room stays as no-show.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }
}
