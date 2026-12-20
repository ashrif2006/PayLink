namespace PayLink.Api.Modules.Payments;

/// <summary>The biller refused the payment and the held funds were released. Final state.</summary>
public sealed class FailedState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>();

    public override PaymentStatus Status => PaymentStatus.Failed;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
