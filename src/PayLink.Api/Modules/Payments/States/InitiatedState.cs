namespace PayLink.Api.Modules.Payments;

/// <summary>The payment exists and nothing has been reserved yet.</summary>
public sealed class InitiatedState : PaymentState
{
    private static readonly IReadOnlySet<PaymentStatus> Allowed = new HashSet<PaymentStatus>
    {
        PaymentStatus.FundsHeld,
        PaymentStatus.Rejected
    };

    public override PaymentStatus Status => PaymentStatus.Initiated;

    protected override IReadOnlySet<PaymentStatus> AllowedTransitions => Allowed;
}
