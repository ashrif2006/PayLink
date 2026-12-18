namespace PayLink.Api.Modules.Notifications;

public interface INotificationSender
{
    NotificationChannel Channel { get; }

    Task SendAsync(Guid notificationId, Guid userId, string message, CancellationToken cancellationToken);
}
