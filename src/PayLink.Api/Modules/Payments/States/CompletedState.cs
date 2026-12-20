namespace PayLink.Api.Modules.Payments;

/// <summary>
/// The biller accepted the payment and the held funds were captured. A genuine refund moves it to
/// Refunded; releasing a hold after a biller decline is not a refund (requirements §refunds).
/// </summary>
public sealed class CompletedState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>
    {
        PaymentStatus.Refunded
    };

    public override PaymentStatus Status => PaymentStatus.Completed;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
