using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

/// <summary>US-22: the customer hears that a completed payment was refunded to the wallet.</summary>
public sealed class PaymentRefundedEventHandler(AppDbContext db)
{
    public Task HandleAsync(PaymentEvent paymentEvent, CancellationToken cancellationToken = default)
        => PaymentCompletedEventHandler.CreateNotificationsAsync(
            paymentEvent,
            PaymentStatus.Refunded,
            "refunded",
            db,
            cancellationToken);
}
