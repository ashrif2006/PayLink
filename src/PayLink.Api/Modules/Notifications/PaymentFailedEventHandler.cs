using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

public sealed class PaymentFailedEventHandler(AppDbContext db)
{
    public Task HandleAsync(PaymentEvent paymentEvent, CancellationToken cancellationToken = default)
        => PaymentCompletedEventHandler.CreateNotificationsAsync(
            paymentEvent,
            PaymentStatus.Failed,
            "failed",
            db,
            cancellationToken);
}
