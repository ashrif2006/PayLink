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
    public string? EntityType { get; private set; }
    public Guid? EntityId { get; private set; }
    public string? ContextInformation { get; private set; }
    public string? SourceType { get; private set; }
    public Guid? SourceRecordId { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private AuditLog() { } // EF Core

    public AuditLog(Guid? actorId, string action, string? reason = null,
        string? entityType = null, Guid? entityId = null,
        string? contextInformation = null, string? sourceType = null,
        Guid? sourceRecordId = null)
    {
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("Audit action is required.", nameof(action));
        if (sourceRecordId.HasValue != !string.IsNullOrWhiteSpace(sourceType))
            throw new ArgumentException("A source type and source record ID must be provided together.");

        Id = Guid.NewGuid();
        ActorId = actorId;
        Action = action.Trim();
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        EntityType = string.IsNullOrWhiteSpace(entityType) ? null : entityType.Trim();
        EntityId = entityId;
        ContextInformation = string.IsNullOrWhiteSpace(contextInformation)
            ? null
            : contextInformation.Trim();
        SourceType = string.IsNullOrWhiteSpace(sourceType) ? null : sourceType.Trim();
        SourceRecordId = sourceRecordId;
        CreatedAt = DateTime.UtcNow;
    }
}
