namespace PayLink.Api.Modules.Notifications;

public sealed class SimulatedPushNotificationSender(
    ILogger<SimulatedPushNotificationSender> logger) : INotificationSender
{
    public NotificationChannel Channel => NotificationChannel.Push;

    public Task SendAsync(
        Guid notificationId,
        Guid userId,
        string message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Simulated push notification {NotificationId} delivered to user {UserId}: {Message}",
            notificationId,
            userId,
            message);
        return Task.CompletedTask;
    }
}
