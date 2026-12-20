namespace PayLink.Api.Modules.Payments;

/// <summary>The amount is reserved in the wallet and the payment has not reached the biller yet.</summary>
public sealed class FundsHeldState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>
    {
        PaymentStatus.SentToBiller
    };

    public override PaymentStatus Status => PaymentStatus.FundsHeld;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
