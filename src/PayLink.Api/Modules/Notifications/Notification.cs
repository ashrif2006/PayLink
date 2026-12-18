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
    Undelivered = 4,
    Sending = 5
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
    public Guid? PaymentEventId { get; private set; }
    public Guid UserId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public NotificationStatus Status { get; private set; } = NotificationStatus.Pending;
    public int RetryCount { get; private set; }
    public string? Message { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? AttemptStartedAt { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    private Notification() { } // EF Core

    public Notification(Guid paymentId, Guid paymentEventId, Guid userId,
        NotificationChannel channel, string message)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("Payment is required.", nameof(paymentId));
        if (paymentEventId == Guid.Empty)
            throw new ArgumentException("Payment event is required.", nameof(paymentEventId));
        if (userId == Guid.Empty)
            throw new ArgumentException("User is required.", nameof(userId));
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("Notification message is required.", nameof(message));

        Id = Guid.NewGuid();
        PaymentId = paymentId;
        PaymentEventId = paymentEventId;
        UserId = userId;
        Channel = channel;
        Message = message.Trim();
        Status = NotificationStatus.Pending;
        CreatedAt = DateTime.UtcNow;
    }

    public void StartAttempt()
    {
        if (Status is not (NotificationStatus.Pending or NotificationStatus.Failed))
            throw new InvalidOperationException("Only pending or failed notifications can be sent.");

        RetryCount++;
        Status = NotificationStatus.Sending;
        AttemptStartedAt = DateTime.UtcNow;
        NextAttemptAt = null;
        LastError = null;
    }

    public void MarkSent()
    {
        Status = NotificationStatus.Sent;
        AttemptStartedAt = null;
        LastError = null;
    }

    public void MarkAttemptFailed(string? error)
    {
        LastError = string.IsNullOrWhiteSpace(error) ? null : error.Trim();
        AttemptStartedAt = null;

        if (RetryCount >= MaxRetries)
        {
            Status = NotificationStatus.Undelivered;
            NextAttemptAt = null;
            return;
        }

        Status = NotificationStatus.Failed;
        NextAttemptAt = RetryCount switch
        {
            1 => DateTime.UtcNow.AddSeconds(30),
            2 => DateTime.UtcNow.AddMinutes(2),
            _ => DateTime.UtcNow
        };
    }

    public void RecoverStaleAttempt(string? error)
    {
        if (Status != NotificationStatus.Sending)
            throw new InvalidOperationException("Only an in-progress notification can be recovered.");

        MarkAttemptFailed(error);
    }
}
