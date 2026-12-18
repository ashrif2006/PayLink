namespace PayLink.Api.Modules.Payments;

public static class PaymentStateMachine
{
    public static bool CanTransition(PaymentStatus current, PaymentStatus next)
        => (current, next) switch
        {
            (PaymentStatus.Initiated, PaymentStatus.FundsHeld) => true,
            (PaymentStatus.Initiated, PaymentStatus.Rejected) => true,
            (PaymentStatus.FundsHeld, PaymentStatus.SentToBiller) => true,
            (PaymentStatus.SentToBiller, PaymentStatus.Completed) => true,
            (PaymentStatus.SentToBiller, PaymentStatus.Failed) => true,
            (PaymentStatus.SentToBiller, PaymentStatus.Unknown) => true,
            (PaymentStatus.Unknown, PaymentStatus.Completed) => true,
            (PaymentStatus.Unknown, PaymentStatus.Failed) => true,
            _ => false
        };

    public static void EnsureCanTransition(PaymentStatus current, PaymentStatus next)
    {
        if (!CanTransition(current, next))
            throw new InvalidOperationException(
                $"Payment cannot transition from {current} to {next}.");
    }
}
