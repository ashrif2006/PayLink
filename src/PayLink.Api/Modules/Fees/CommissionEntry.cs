namespace PayLink.Api.Modules.Fees;

public enum CommissionStatus
{
    Pending = 1,
    Credited = 2,
    Reversed = 3
}

/// <summary>The commission an agent earns on a completed payment (US-17: 40% of the service fee).</summary>
public class CommissionEntry
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentId { get; private set; }
    public Guid AgentId { get; private set; }
    public decimal CommissionAmount { get; private set; }
    public CommissionStatus Status { get; private set; } = CommissionStatus.Pending;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private CommissionEntry() { } // EF Core

    public CommissionEntry(Guid paymentId, Guid agentId, decimal commissionAmount)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("Payment is required.", nameof(paymentId));
        if (agentId == Guid.Empty)
            throw new ArgumentException("Agent is required.", nameof(agentId));
        if (commissionAmount < 0)
            throw new ArgumentException("Commission cannot be negative.", nameof(commissionAmount));

        Id = Guid.NewGuid();
        PaymentId = paymentId;
        AgentId = agentId;
        CommissionAmount = commissionAmount;
        Status = CommissionStatus.Pending;
        CreatedAt = DateTime.UtcNow;
    }

    public void Credit() => Status = CommissionStatus.Credited;

    public void Reverse() => Status = CommissionStatus.Reversed;
}
