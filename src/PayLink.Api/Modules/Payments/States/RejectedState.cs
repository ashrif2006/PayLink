namespace PayLink.Api.Modules.Payments;

/// <summary>The payment was refused before any money moved (fraud, limits, insufficient balance). Final state.</summary>
public sealed class RejectedState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>();

    public override PaymentStatus Status => PaymentStatus.Rejected;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
