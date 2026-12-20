namespace PayLink.Api.Modules.Payments;

/// <summary>
/// The payment lifecycle as a table of states. Every status has one <see cref="IPaymentState"/>
/// object that owns its allowed transitions, so the rules live with the state and not in a switch.
/// </summary>
public static class PaymentStateMachine
{
    private static readonly IReadOnlyDictionary<PaymentStatus, IPaymentState> States =
        new IPaymentState[]
        {
            new InitiatedState(),
            new FundsHeldState(),
            new SentToBillerState(),
            new CompletedState(),
            new FailedState(),
            new UnknownState(),
            new RejectedState(),
            new RefundedState()
        }.ToDictionary(state => state.Status);

    public static IPaymentState For(PaymentStatus status)
        => States.TryGetValue(status, out var state)
            ? state
            : throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown payment status.");

    public static bool CanTransition(PaymentStatus current, PaymentStatus next)
        => For(current).CanTransitionTo(next);

    public static void EnsureCanTransition(PaymentStatus current, PaymentStatus next)
        => For(current).EnsureCanTransitionTo(next);
}
