namespace PayLink.Api.Modules.Payments;

/// <summary>The captured amount was returned to the customer. Final state.</summary>
public sealed class RefundedState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>();

    public override PaymentStatus Status => PaymentStatus.Refunded;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
