namespace PayLink.Api.Modules.Payments;

/// <summary>
/// Shared behaviour of every payment state: the transition check and the actual move. Each concrete
/// state only declares its own <see cref="Status"/> and the states that may follow it.
/// </summary>
public abstract class PaymentState : IPaymentState
{
    public abstract PaymentStatus Status { get; }

    protected abstract IReadOnlySet<PaymentStatus> AllowedTransitions { get; }

    public bool CanTransitionTo(PaymentStatus next) => AllowedTransitions.Contains(next);

    public void EnsureCanTransitionTo(PaymentStatus next)
    {
        if (!CanTransitionTo(next))
            throw new InvalidOperationException(
                $"Payment cannot transition from {Status} to {next}.");
    }

    public void Change(Payment payment, PaymentStatus next, string? reason)
    {
        if (next == Status)
            throw new InvalidOperationException("The payment is already in that state.");

        EnsureCanTransitionTo(next);
        payment.ApplyStatus(next, reason);
    }
}
