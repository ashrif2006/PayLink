namespace PayLink.Api.Modules.Payments;

/// <summary>
/// Observer of payment lifecycle events (Observer pattern). Every implementation is notified after a
/// payment transition has been committed, so an observer never sees a state that later rolls back.
/// </summary>
public interface IPaymentObserver
{
    Task OnPaymentChangedAsync(PaymentEvent paymentEvent, CancellationToken ct = default);
}

/// <summary>
/// Subject of the Observer pattern. Publishing one committed <see cref="PaymentEvent"/> reaches every
/// registered observer; one failing observer never stops the others.
/// </summary>
public interface IPaymentEventPublisher
{
    Task PublishAsync(PaymentEvent paymentEvent, CancellationToken ct = default);
}
