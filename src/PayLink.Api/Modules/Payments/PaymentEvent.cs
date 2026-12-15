namespace PayLink.Api.Modules.Payments;

/// <summary>One recorded state transition of a payment (US-20: full payment history).</summary>
public class PaymentEvent
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentId { get; private set; }
    public PaymentStatus? FromStatus { get; private set; }
    public PaymentStatus ToStatus { get; private set; }
    public string? Reason { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private PaymentEvent() { } // EF Core

    public PaymentEvent(Guid paymentId, PaymentStatus? fromStatus, PaymentStatus toStatus, string? reason = null)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("Payment is required.", nameof(paymentId));

        Id = Guid.NewGuid();
        PaymentId = paymentId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        CreatedAt = DateTime.UtcNow;
    }
}
