using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

public sealed class PaymentCompletedEventHandler(AppDbContext db)
{
    public Task HandleAsync(PaymentEvent paymentEvent, CancellationToken cancellationToken = default)
        => CreateNotificationsAsync(
            paymentEvent,
            PaymentStatus.Completed,
            "completed",
            db,
            cancellationToken);

    internal static async Task CreateNotificationsAsync(
        PaymentEvent paymentEvent,
        PaymentStatus expectedStatus,
        string statusText,
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (paymentEvent.ToStatus != expectedStatus)
            return;

        var payment = await db.Payments
            .AsNoTracking()
            .SingleAsync(p => p.Id == paymentEvent.PaymentId, cancellationToken);
        var existingChannels = await db.Notifications
            .Where(n => n.PaymentEventId == paymentEvent.Id)
            .Select(n => n.Channel)
            .ToListAsync(cancellationToken);
        var message = $"Your payment {payment.Id} has {statusText}.";

        foreach (var channel in Enum.GetValues<NotificationChannel>())
        {
            if (!existingChannels.Contains(channel))
            {
                db.Notifications.Add(new Notification(
                    payment.Id,
                    paymentEvent.Id,
                    payment.InitiatedByUserId,
                    channel,
                    message));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
