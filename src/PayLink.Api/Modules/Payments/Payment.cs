namespace PayLink.Api.Modules.Payments;

/// <summary>Payment lifecycle states, from docs/design/payment-state.mmd.</summary>
public enum PaymentStatus
{
    Initiated = 1,
    FundsHeld = 2,
    SentToBiller = 3,
    Completed = 4,
    Failed = 5,
    Unknown = 6,
    Rejected = 7,
    Refunded = 8
}

/// <summary>A bill payment. Owned by the Payment Processing module.</summary>
public class Payment
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid InitiatedByUserId { get; private set; }
    public Guid WalletId { get; private set; }
    public Guid BillerServiceId { get; private set; }

    /// <summary>Set when an agent pays on behalf of a customer (US-17).</summary>
    public Guid? AgentId { get; private set; }

    public string IdempotencyKey { get; private set; } = string.Empty;
    public string RequestHash { get; private set; } = string.Empty;
    public string? BillerReference { get; private set; }
    public decimal Amount { get; private set; }
    public decimal Fee { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public PaymentStatus Status { get; private set; } = PaymentStatus.Initiated;
    public string? RejectReason { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    // Optimistic concurrency: two requests must not move the same payment at once.
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    private Payment() { } // EF Core

    public Payment(Guid initiatedByUserId, Guid walletId, Guid billerServiceId,
                   string idempotencyKey, string requestHash,
                   decimal amount, decimal fee, Guid? agentId = null, string currency = "EGP")
    {
        if (initiatedByUserId == Guid.Empty)
            throw new ArgumentException("The user who initiates the payment is required.", nameof(initiatedByUserId));
        if (walletId == Guid.Empty)
            throw new ArgumentException("The paying wallet is required.", nameof(walletId));
        if (billerServiceId == Guid.Empty)
            throw new ArgumentException("The biller service is required.", nameof(billerServiceId));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));
        if (string.IsNullOrWhiteSpace(requestHash))
            throw new ArgumentException("Request hash is required.", nameof(requestHash));
        if (amount <= 0)
            throw new ArgumentException("Amount must be greater than zero.", nameof(amount));
        if (fee < 0)
            throw new ArgumentException("Fee cannot be negative.", nameof(fee));
        if (string.IsNullOrWhiteSpace(currency))
            throw new ArgumentException("Currency is required.", nameof(currency));

        Id = Guid.NewGuid();
        InitiatedByUserId = initiatedByUserId;
        WalletId = walletId;
        BillerServiceId = billerServiceId;
        AgentId = agentId;
        IdempotencyKey = idempotencyKey.Trim();
        RequestHash = requestHash.Trim();
        Amount = amount;
        Fee = fee;
        TotalAmount = amount + fee;
        Currency = currency.Trim().ToUpperInvariant();
        Status = PaymentStatus.Initiated;
        CreatedAt = DateTime.UtcNow;
    }

    /// <summary>The state object that currently governs this payment.</summary>
    public IPaymentState State => PaymentStateMachine.For(Status);

    /// <summary>
    /// Moves the payment only when the lifecycle permits the transition. The current state decides.
    /// </summary>
    public void ChangeStatus(PaymentStatus next, string? reason = null)
        => State.Change(this, next, reason);

    /// <summary>Applies an already-approved transition. Only <see cref="PaymentState"/> calls this.</summary>
    internal void ApplyStatus(PaymentStatus next, string? reason)
    {
        Status = next;

        if (next is PaymentStatus.Rejected or PaymentStatus.Failed)
            RejectReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public void SetBillerReference(string? billerReference)
        => BillerReference = string.IsNullOrWhiteSpace(billerReference) ? null : billerReference.Trim();
}
