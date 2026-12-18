using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

public sealed class PaymentEventPollingService(
    AppDbContext db,
    PaymentCompletedEventHandler completedHandler,
    PaymentFailedEventHandler failedHandler,
    ILogger<PaymentEventPollingService> logger)
{
    public async Task ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var events = await db.PaymentEvents
            .AsNoTracking()
            .Where(e =>
                (e.ToStatus == PaymentStatus.Completed || e.ToStatus == PaymentStatus.Failed) &&
                db.Notifications.Count(n => n.PaymentEventId == e.Id) < 2)
            .OrderBy(e => e.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var paymentEvent in events)
        {
            try
            {
                if (paymentEvent.ToStatus == PaymentStatus.Completed)
                    await completedHandler.HandleAsync(paymentEvent, cancellationToken);
                else
                    await failedHandler.HandleAsync(paymentEvent, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Could not create notifications for payment event {PaymentEventId}.",
                    paymentEvent.Id);
            }
        }
    }
}
