namespace PayLink.Api.Modules.Payments;

public enum DisputeStatus
{
    Open = 1,
    Upheld = 2,
    Rejected = 3
}

/// <summary>
/// UC-17 / US-20: a customer dispute about a payment, opened and resolved by support. Resolving a
/// dispute as Upheld can refund the payment. Owned by the Payment Processing module.
/// </summary>
public class PaymentDispute
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentId { get; private set; }
    public Guid OpenedByUserId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DisputeStatus Status { get; private set; } = DisputeStatus.Open;
    public string? Resolution { get; private set; }
    public DateTime OpenedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; private set; }

    private PaymentDispute() { } // EF Core

    public PaymentDispute(Guid paymentId, Guid openedByUserId, string reason)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("Payment is required.", nameof(paymentId));
        if (openedByUserId == Guid.Empty)
            throw new ArgumentException("The user who opened the dispute is required.", nameof(openedByUserId));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A dispute reason is required.", nameof(reason));

        Id = Guid.NewGuid();
        PaymentId = paymentId;
        OpenedByUserId = openedByUserId;
        Reason = reason.Trim();
        Status = DisputeStatus.Open;
        OpenedAt = DateTime.UtcNow;
    }

    public void Resolve(bool upheld, string resolution)
    {
        if (Status != DisputeStatus.Open)
            throw new InvalidOperationException("The dispute is already resolved.");
        if (string.IsNullOrWhiteSpace(resolution))
            throw new ArgumentException("A resolution is required.", nameof(resolution));

        Status = upheld ? DisputeStatus.Upheld : DisputeStatus.Rejected;
        Resolution = resolution.Trim();
        ResolvedAt = DateTime.UtcNow;
    }
}
