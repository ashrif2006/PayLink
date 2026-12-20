namespace PayLink.Api.Modules.Payments;

/// <summary>
/// The biller outcome could not be confirmed and the funds stay held. The payment leaves this state
/// only when the true outcome is established.
/// </summary>
public sealed class UnknownState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>
    {
        PaymentStatus.Completed,
        PaymentStatus.Failed
    };

    public override PaymentStatus Status => PaymentStatus.Unknown;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
