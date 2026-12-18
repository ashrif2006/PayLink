namespace PayLink.Api.Modules.Notifications;

public sealed class SimulatedSmsNotificationSender(
    ILogger<SimulatedSmsNotificationSender> logger) : INotificationSender
{
    public NotificationChannel Channel => NotificationChannel.Sms;

    public Task SendAsync(
        Guid notificationId,
        Guid userId,
        string message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Simulated SMS {NotificationId} delivered to user {UserId}: {Message}",
            notificationId,
            userId,
            message);
        return Task.CompletedTask;
    }
}
