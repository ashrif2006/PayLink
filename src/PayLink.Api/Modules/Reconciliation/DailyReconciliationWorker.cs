namespace PayLink.Api.Modules.Reconciliation;

public sealed class DailyReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<DailyReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DateOnly? lastSuccessfulDate = null;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            var date = DateOnly.FromDateTime(DateTime.UtcNow);
            if (lastSuccessfulDate != date)
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var service = scope.ServiceProvider.GetRequiredService<ReconciliationService>();
                    await service.GenerateDailyReportAsync(date, stoppingToken);
                    lastSuccessfulDate = date;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Daily reconciliation for {ReportDate} failed; it will be retried.", date);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
