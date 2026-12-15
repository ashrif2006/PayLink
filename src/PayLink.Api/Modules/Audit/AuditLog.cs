namespace PayLink.Api.Modules.Audit;

/// <summary>
/// Immutable audit record (US-24). TargetType + TargetId say which record was affected, so a
/// ledger entry or a payment can be traced back to its audit trail. ActorId is null for
/// system-triggered movements that no human performed.
/// </summary>
public class AuditLog
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? ActorId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public string? TargetType { get; private set; }
    public Guid? TargetId { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private AuditLog() { } // EF Core

    public AuditLog(Guid? actorId, string action, string? reason = null,
                    string? targetType = null, Guid? targetId = null)
    {
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("Audit action is required.", nameof(action));

        Id = Guid.NewGuid();
        ActorId = actorId;
        Action = action.Trim();
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        TargetType = string.IsNullOrWhiteSpace(targetType) ? null : targetType.Trim();
        TargetId = targetId;
        CreatedAt = DateTime.UtcNow;
    }
}
