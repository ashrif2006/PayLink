using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

public sealed class PaymentEventPollingService(
    AppDbContext db,
    IPaymentEventPublisher publisher,
    ILogger<PaymentEventPollingService> logger)
{
    public async Task ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var events = await db.PaymentEvents
            .AsNoTracking()
            .Where(e =>
                (e.ToStatus == PaymentStatus.Completed ||
                 e.ToStatus == PaymentStatus.Failed ||
                 e.ToStatus == PaymentStatus.Refunded) &&
                db.Notifications.Count(n => n.PaymentEventId == e.Id) < 2)
            .OrderBy(e => e.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var paymentEvent in events)
        {
            try
            {
                // The poller only finds the events that are due; the publisher hands each one to
                // every observer, so Notifications is one observer rather than the only consumer.
                await publisher.PublishAsync(paymentEvent, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Could not process payment event {PaymentEventId}.",
                    paymentEvent.Id);
            }
        }
    }
}
