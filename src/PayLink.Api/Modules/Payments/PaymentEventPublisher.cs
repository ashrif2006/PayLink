namespace PayLink.Api.Modules.Payments;

public sealed class PaymentEventPublisher(
    IEnumerable<IPaymentObserver> observers,
    ILogger<PaymentEventPublisher> logger) : IPaymentEventPublisher
{
    public async Task PublishAsync(PaymentEvent paymentEvent, CancellationToken ct = default)
    {
        foreach (var observer in observers)
        {
            try
            {
                await observer.OnPaymentChangedAsync(paymentEvent, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                // Notifications, audit and any future observer are independent: one failing observer
                // must not stop the others, and the event stays unpublished for the retry poller.
                logger.LogError(
                    exception,
                    "Payment observer {Observer} failed for payment event {PaymentEventId}.",
                    observer.GetType().Name,
                    paymentEvent.Id);
            }
        }
    }
}
