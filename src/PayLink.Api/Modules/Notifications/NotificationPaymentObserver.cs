using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

/// <summary>
/// The Notifications module as an observer of the payment lifecycle. It turns a committed Completed
/// Failed or Refunded event into one SMS and one push notification (US-22, US-23); every other transition is
/// ignored. The two handlers stay the place where a notification row is built.
/// </summary>
public sealed class NotificationPaymentObserver(
    PaymentCompletedEventHandler completedHandler,
    PaymentFailedEventHandler failedHandler,
    PaymentRefundedEventHandler refundedHandler) : IPaymentObserver
{
    public Task OnPaymentChangedAsync(PaymentEvent paymentEvent, CancellationToken ct = default)
        => paymentEvent.ToStatus switch
        {
            PaymentStatus.Completed => completedHandler.HandleAsync(paymentEvent, ct),
            PaymentStatus.Failed => failedHandler.HandleAsync(paymentEvent, ct),
            PaymentStatus.Refunded => refundedHandler.HandleAsync(paymentEvent, ct),
            _ => Task.CompletedTask
        };
}
