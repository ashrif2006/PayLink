namespace PayLink.Api.Modules.Audit;

public interface IAuditLogWriter
{
    Task RecordAsync(
        Guid? actorId,
        string action,
        string? reason,
        string? entityType,
        Guid? entityId,
        string? contextInformation,
        CancellationToken cancellationToken = default);
}
