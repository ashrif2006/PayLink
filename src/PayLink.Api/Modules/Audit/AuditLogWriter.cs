using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Audit;

public sealed class AuditLogWriter(AppDbContext db) : IAuditLogWriter
{
    public async Task RecordAsync(
        Guid? actorId,
        string action,
        string? reason,
        string? entityType,
        Guid? entityId,
        string? contextInformation,
        CancellationToken cancellationToken = default)
    {
        await AddAsync(
            actorId,
            action,
            reason,
            entityType,
            entityId,
            contextInformation,
            null,
            null,
            cancellationToken);
    }

    internal async Task AddAsync(
        Guid? actorId,
        string action,
        string? reason,
        string? entityType,
        Guid? entityId,
        string? contextInformation,
        string? sourceType,
        Guid? sourceRecordId,
        CancellationToken cancellationToken)
    {
        if (sourceRecordId.HasValue &&
            await db.AuditLogs.AnyAsync(
                log => log.SourceType == sourceType && log.SourceRecordId == sourceRecordId,
                cancellationToken))
        {
            return;
        }

        var auditLog = new AuditLog(
            actorId,
            action,
            reason,
            entityType,
            entityId,
            contextInformation,
            sourceType,
            sourceRecordId);
        db.AuditLogs.Add(auditLog);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (sourceRecordId.HasValue)
        {
            db.Entry(auditLog).State = EntityState.Detached;
            if (await db.AuditLogs.AnyAsync(
                    log => log.SourceType == sourceType && log.SourceRecordId == sourceRecordId,
                    cancellationToken))
            {
                return;
            }

            throw;
        }
    }
}
