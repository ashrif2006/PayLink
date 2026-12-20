namespace PayLink.Api.Modules.Payments;

/// <summary>
/// One lifecycle state of a payment (State pattern). A state knows which states may follow it and
/// applies the move to the payment; the allowed transitions are the table in the student brief §2.5
/// and docs/design/payment-state.mmd.
/// </summary>
public interface IPaymentState
{
    PaymentStatus Status { get; }

    bool CanTransitionTo(PaymentStatus next);

    void EnsureCanTransitionTo(PaymentStatus next);

    /// <summary>Moves the payment to <paramref name="next"/> when this state allows it.</summary>
    void Change(Payment payment, PaymentStatus next, string? reason);
}
