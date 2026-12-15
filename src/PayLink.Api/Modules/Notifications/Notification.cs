namespace PayLink.Api.Modules.Notifications;

public enum NotificationChannel
{
    Sms = 1,
    Push = 2
}

public enum NotificationStatus
{
    Pending = 1,
    Sent = 2,
    Failed = 3,
    Undelivered = 4
}

/// <summary>
/// One notification for one payment (US-22, US-23). Delivery never changes the payment outcome,
/// and a failed attempt is retried up to three times before the row is marked UNDELIVERED.
/// </summary>
public class Notification
{
    public const int MaxRetries = 3;

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public NotificationStatus Status { get; private set; } = NotificationStatus.Pending;
    public int RetryCount { get; private set; }
    public string? Message { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private Notification() { } // EF Core

    public Notification(Guid paymentId, NotificationChannel channel, string message)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("Payment is required.", nameof(paymentId));
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("Notification message is required.", nameof(message));

        Id = Guid.NewGuid();
        PaymentId = paymentId;
        Channel = channel;
        Message = message.Trim();
        Status = NotificationStatus.Pending;
        CreatedAt = DateTime.UtcNow;
    }

    public void MarkSent()
    {
        Status = NotificationStatus.Sent;
        LastError = null;
    }

    public void MarkAttemptFailed(string? error)
    {
        RetryCount++;
        LastError = string.IsNullOrWhiteSpace(error) ? null : error.Trim();
        Status = RetryCount >= MaxRetries ? NotificationStatus.Undelivered : NotificationStatus.Pending;
    }
}
