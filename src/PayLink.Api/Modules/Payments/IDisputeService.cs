namespace PayLink.Api.Modules.Payments;

public sealed record DisputeResponse(
    Guid Id,
    Guid PaymentId,
    Guid OpenedByUserId,
    string Reason,
    DisputeStatus Status,
    string? Resolution,
    DateTime OpenedAt,
    DateTime? ResolvedAt);

public sealed record OpenDisputeRequest(Guid PaymentId, string Reason);

public sealed record ResolveDisputeRequest(bool Upheld, string Resolution, bool Refund = false);

/// <summary>UC-17: support opens a dispute on a payment, lists the open ones and resolves them.</summary>
public interface IDisputeService
{
    Task<DisputeResponse> OpenAsync(
        Guid paymentId,
        Guid openedByUserId,
        string reason,
        CancellationToken ct = default);

    Task<IReadOnlyList<DisputeResponse>> ListAsync(
        DisputeStatus? status = null,
        CancellationToken ct = default);

    /// <summary>
    /// Resolves an open dispute. When it is upheld and <paramref name="refund"/> is set, the payment
    /// is refunded to the customer first; a payment that cannot be refunded leaves the dispute open.
    /// </summary>
    Task<DisputeResponse> ResolveAsync(
        Guid disputeId,
        bool upheld,
        string resolution,
        bool refund,
        CancellationToken ct = default);
}

/// <summary>Thrown when a dispute is resolved twice; the API turns it into 409.</summary>
public class DisputeAlreadyResolvedException : Exception
{
    public DisputeAlreadyResolvedException(Guid disputeId, DisputeStatus status)
        : base($"Dispute '{disputeId}' is already {status}.")
    {
        DisputeId = disputeId;
        Status = status;
    }

    public Guid DisputeId { get; }
    public DisputeStatus Status { get; }
}
