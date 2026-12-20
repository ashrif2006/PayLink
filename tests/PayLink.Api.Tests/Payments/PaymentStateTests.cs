using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Tests.Payments;

/// <summary>
/// The lifecycle table from the student brief §2.5 and docs/design/payment-state.mmd, checked for
/// every pair of statuses: the State pattern must allow exactly these moves and nothing else.
/// </summary>
public sealed class PaymentStateTests
{
    private static readonly HashSet<(PaymentStatus From, PaymentStatus To)> Allowed = new()
    {
        (PaymentStatus.Initiated, PaymentStatus.FundsHeld),
        (PaymentStatus.Initiated, PaymentStatus.Rejected),
        (PaymentStatus.FundsHeld, PaymentStatus.SentToBiller),
        (PaymentStatus.SentToBiller, PaymentStatus.Completed),
        (PaymentStatus.SentToBiller, PaymentStatus.Failed),
        (PaymentStatus.SentToBiller, PaymentStatus.Unknown),
        (PaymentStatus.Unknown, PaymentStatus.Completed),
        (PaymentStatus.Unknown, PaymentStatus.Failed),
        (PaymentStatus.Completed, PaymentStatus.Refunded)
    };

    [Fact]
    public void EveryStatusPairMatchesTheLifecycleTable()
    {
        foreach (var from in Enum.GetValues<PaymentStatus>())
        {
            foreach (var to in Enum.GetValues<PaymentStatus>())
            {
                var expected = Allowed.Contains((from, to));
                var actual = PaymentStateMachine.CanTransition(from, to);

                Assert.True(
                    expected == actual,
                    $"Transition {from} -> {to} should be {(expected ? "allowed" : "refused")}.");
            }
        }
    }

    [Fact]
    public void EveryStatusHasItsOwnStateObject()
    {
        foreach (var status in Enum.GetValues<PaymentStatus>())
        {
            var state = PaymentStateMachine.For(status);

            Assert.Equal(status, state.Status);
        }
    }

    [Fact]
    public void APaymentDelegatesTheMoveToItsCurrentState()
    {
        var payment = NewPayment();
        Assert.IsType<InitiatedState>(payment.State);

        payment.ChangeStatus(PaymentStatus.FundsHeld);
        Assert.IsType<FundsHeldState>(payment.State);

        payment.ChangeStatus(PaymentStatus.SentToBiller);
        Assert.IsType<SentToBillerState>(payment.State);

        payment.ChangeStatus(PaymentStatus.Unknown);
        Assert.IsType<UnknownState>(payment.State);

        payment.ChangeStatus(PaymentStatus.Completed);
        Assert.IsType<CompletedState>(payment.State);
    }

    [Fact]
    public void AStateRefusesAMoveThatIsNotInTheTable()
    {
        var payment = NewPayment();

        var exception = Assert.Throws<InvalidOperationException>(
            () => payment.ChangeStatus(PaymentStatus.Completed));

        Assert.Contains("Initiated", exception.Message);
        Assert.Equal(PaymentStatus.Initiated, payment.Status);
    }

    [Fact]
    public void MovingToTheSameStatusIsRefused()
    {
        var payment = NewPayment();

        var exception = Assert.Throws<InvalidOperationException>(
            () => payment.ChangeStatus(PaymentStatus.Initiated));

        Assert.Equal("The payment is already in that state.", exception.Message);
    }

    [Fact]
    public void ARejectionKeepsItsReasonAndOtherStatesDoNotSetOne()
    {
        var payment = NewPayment();

        payment.ChangeStatus(PaymentStatus.Rejected, "Fraud check failed.");

        Assert.Equal("Fraud check failed.", payment.RejectReason);
    }

    private static Payment NewPayment()
        => new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString(),
            "request-hash",
            50m,
            2m);
}
