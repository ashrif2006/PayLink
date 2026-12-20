namespace PayLink.Api.Modules.Payments;

/// <summary>The request is with the biller; the outcome decides where the payment goes next.</summary>
public sealed class SentToBillerState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>
    {
        PaymentStatus.Completed,
        PaymentStatus.Failed,
        PaymentStatus.Unknown
    };

    public override PaymentStatus Status => PaymentStatus.SentToBiller;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
