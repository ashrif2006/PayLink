using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Notifications;

public sealed class NotificationDeliveryService(
    AppDbContext db,
    IEnumerable<INotificationSender> senders,
    ILogger<NotificationDeliveryService> logger)
{
    private static readonly TimeSpan AttemptLease = TimeSpan.FromMinutes(5);

    public async Task ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var staleBefore = DateTime.UtcNow - AttemptLease;
        var notifications = await db.Notifications
            .Where(n =>
                (n.Status == NotificationStatus.Pending &&
                 n.RetryCount < Notification.MaxRetries &&
                 (n.NextAttemptAt == null || n.NextAttemptAt <= now)) ||
                (n.Status == NotificationStatus.Failed &&
                 n.RetryCount < Notification.MaxRetries &&
                 n.NextAttemptAt != null &&
                 n.NextAttemptAt <= now) ||
                (n.Status == NotificationStatus.Sending &&
                 n.AttemptStartedAt != null &&
                 n.AttemptStartedAt < staleBefore))
            .OrderBy(n => n.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            if (notification.Status == NotificationStatus.Sending)
            {
                if (notification.RetryCount >= Notification.MaxRetries)
                {
                    notification.RecoverStaleAttempt("Delivery result could not be confirmed.");
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }

                notification.RecoverStaleAttempt("Previous delivery attempt expired.");
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            notification.StartAttempt();
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(notification).State = EntityState.Detached;
                continue;
            }

            var sender = senders.SingleOrDefault(candidate => candidate.Channel == notification.Channel);
            try
            {
                if (sender is null)
                    throw new InvalidOperationException($"No sender is registered for {notification.Channel}.");

                await sender.SendAsync(
                    notification.Id,
                    notification.UserId,
                    notification.Message!,
                    cancellationToken);
                notification.MarkSent();
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                notification.MarkAttemptFailed("Delivery attempt failed.");
                await db.SaveChangesAsync(cancellationToken);
                logger.LogWarning(
                    "Notification {NotificationId} delivery attempt {Attempt} failed: {ErrorType}.",
                    notification.Id,
                    notification.RetryCount,
                    exception.GetType().Name);
            }
        }
    }
}
