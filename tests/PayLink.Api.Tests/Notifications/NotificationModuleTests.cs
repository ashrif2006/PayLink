using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Notifications;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Tests.Notifications;

public sealed class NotificationModuleTests
{
    [Fact]
    public async Task Completed_event_creates_sms_and_push_for_the_payment_user()
    {
        await using var db = CreateDbContext();
        var (payment, user, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);

        await new PaymentCompletedEventHandler(db).HandleAsync(paymentEvent);

        var notifications = await db.Notifications.OrderBy(n => n.Channel).ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, notification =>
        {
            Assert.Equal(payment.Id, notification.PaymentId);
            Assert.Equal(paymentEvent.Id, notification.PaymentEventId);
            Assert.Equal(user.Id, notification.UserId);
            Assert.Contains("completed", notification.Message);
        });
        Assert.Contains(notifications, n => n.Channel == NotificationChannel.Sms);
        Assert.Contains(notifications, n => n.Channel == NotificationChannel.Push);
    }

    [Fact]
    public async Task Failed_event_creates_failed_sms_and_push_notifications()
    {
        await using var db = CreateDbContext();
        var (_, _, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Failed);

        await new PaymentFailedEventHandler(db).HandleAsync(paymentEvent);

        Assert.Equal(2, await db.Notifications.CountAsync());
        Assert.All(await db.Notifications.ToListAsync(), notification =>
        {
            Assert.Equal(NotificationStatus.Pending, notification.Status);
            Assert.Contains("failed", notification.Message);
        });
    }

    [Fact]
    public async Task Duplicate_event_processing_does_not_duplicate_notifications()
    {
        await using var db = CreateDbContext();
        var (_, _, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);
        var handler = new PaymentCompletedEventHandler(db);

        await handler.HandleAsync(paymentEvent);
        await handler.HandleAsync(paymentEvent);

        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Sms_and_push_senders_are_dispatched_independently()
    {
        await using var db = CreateDbContext();
        var (_, user, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);
        db.Notifications.AddRange(
            new Notification(paymentEvent.PaymentId, paymentEvent.Id, user.Id, NotificationChannel.Sms, "sms"),
            new Notification(paymentEvent.PaymentId, paymentEvent.Id, user.Id, NotificationChannel.Push, "push"));
        await db.SaveChangesAsync();

        var sms = new RecordingSender(NotificationChannel.Sms);
        var push = new RecordingSender(NotificationChannel.Push);
        var delivery = new NotificationDeliveryService(
            db,
            new INotificationSender[] { sms, push },
            NullLogger<NotificationDeliveryService>.Instance);

        await delivery.ProcessBatchAsync();

        Assert.Equal(1, sms.SendCount);
        Assert.Equal(1, push.SendCount);
        Assert.All(await db.Notifications.ToListAsync(), n => Assert.Equal(NotificationStatus.Sent, n.Status));
    }

    [Fact]
    public async Task Failed_delivery_is_retried_three_times_then_marked_undelivered()
    {
        await using var db = CreateDbContext();
        var (_, user, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Failed);
        db.Notifications.Add(new Notification(
            paymentEvent.PaymentId,
            paymentEvent.Id,
            user.Id,
            NotificationChannel.Sms,
            "message"));
        await db.SaveChangesAsync();

        var sender = new RecordingSender(NotificationChannel.Sms, shouldFail: true);
        var delivery = new NotificationDeliveryService(
            db,
            new[] { sender },
            NullLogger<NotificationDeliveryService>.Instance);

        await delivery.ProcessBatchAsync();
        var first = await db.Notifications.SingleAsync();
        Assert.Equal(NotificationStatus.Failed, first.Status);
        Assert.True(first.NextAttemptAt > DateTime.UtcNow);

        db.Entry(first).Property(n => n.NextAttemptAt).CurrentValue = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await delivery.ProcessBatchAsync();
        Assert.Equal(NotificationStatus.Failed, (await db.Notifications.SingleAsync()).Status);

        var second = await db.Notifications.SingleAsync();
        db.Entry(second).Property(n => n.NextAttemptAt).CurrentValue = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await delivery.ProcessBatchAsync();

        var notification = await db.Notifications.SingleAsync();
        Assert.Equal(3, sender.SendCount);
        Assert.Equal(3, notification.RetryCount);
        Assert.Equal(NotificationStatus.Undelivered, notification.Status);
    }

    [Fact]
    public async Task Delivery_failure_does_not_change_the_payment_outcome()
    {
        await using var db = CreateDbContext();
        var (payment, user, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);
        db.Notifications.Add(new Notification(
            payment.Id,
            paymentEvent.Id,
            user.Id,
            NotificationChannel.Push,
            "message"));
        await db.SaveChangesAsync();

        var delivery = new NotificationDeliveryService(
            db,
            new[] { new RecordingSender(NotificationChannel.Push, shouldFail: true) },
            NullLogger<NotificationDeliveryService>.Instance);

        await delivery.ProcessBatchAsync();

        Assert.Equal(PaymentStatus.Completed, (await db.Payments.SingleAsync()).Status);
        Assert.Equal(NotificationStatus.Failed, (await db.Notifications.SingleAsync()).Status);
    }

    [Fact]
    public async Task Notification_is_not_retried_before_next_attempt_time()
    {
        await using var db = CreateDbContext();
        var (_, user, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);
        db.Notifications.Add(new Notification(
            paymentEvent.PaymentId,
            paymentEvent.Id,
            user.Id,
            NotificationChannel.Sms,
            "message"));
        await db.SaveChangesAsync();

        var sender = new RecordingSender(NotificationChannel.Sms, shouldFail: true);
        var delivery = new NotificationDeliveryService(
            db,
            new[] { sender },
            NullLogger<NotificationDeliveryService>.Instance);

        await delivery.ProcessBatchAsync();
        await delivery.ProcessBatchAsync();

        Assert.Equal(1, sender.SendCount);
        Assert.Equal(NotificationStatus.Failed, (await db.Notifications.SingleAsync()).Status);
    }

    [Fact]
    public async Task Provider_idempotency_key_is_stable_across_retries()
    {
        await using var db = CreateDbContext();
        var (_, user, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);
        var notification = new Notification(
            paymentEvent.PaymentId,
            paymentEvent.Id,
            user.Id,
            NotificationChannel.Push,
            "message");
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var sender = new RecordingSender(NotificationChannel.Push, shouldFail: true);
        var delivery = new NotificationDeliveryService(
            db,
            new[] { sender },
            NullLogger<NotificationDeliveryService>.Instance);

        await delivery.ProcessBatchAsync();
        db.Entry(notification).Property(n => n.NextAttemptAt).CurrentValue = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await delivery.ProcessBatchAsync();

        Assert.All(sender.NotificationIds, id => Assert.Equal(notification.Id, id));
    }

    [Fact]
    public async Task Publisher_reaches_the_notification_observer()
    {
        await using var db = CreateDbContext();
        var (_, _, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Completed);
        var publisher = new PaymentEventPublisher(
            new IPaymentObserver[]
            {
                new NotificationPaymentObserver(
                    new PaymentCompletedEventHandler(db),
                    new PaymentFailedEventHandler(db),
                    new PaymentRefundedEventHandler(db))
            },
            NullLogger<PaymentEventPublisher>.Instance);

        await publisher.PublishAsync(paymentEvent);

        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task One_failing_observer_does_not_stop_the_notification_observer()
    {
        await using var db = CreateDbContext();
        var (_, _, paymentEvent) = await SeedPaymentAsync(db, PaymentStatus.Failed);
        var publisher = new PaymentEventPublisher(
            new IPaymentObserver[]
            {
                new ThrowingObserver(),
                new NotificationPaymentObserver(
                    new PaymentCompletedEventHandler(db),
                    new PaymentFailedEventHandler(db),
                    new PaymentRefundedEventHandler(db))
            },
            NullLogger<PaymentEventPublisher>.Instance);

        await publisher.PublishAsync(paymentEvent);

        var notifications = await db.Notifications.ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, n => Assert.Contains("failed", n.Message));
    }

    private sealed class ThrowingObserver : IPaymentObserver
    {
        public Task OnPaymentChangedAsync(PaymentEvent paymentEvent, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated observer failure.");
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static async Task<(Payment Payment, User User, PaymentEvent Event)> SeedPaymentAsync(
        AppDbContext db,
        PaymentStatus finalStatus)
    {
        var user = new User("Test customer");
        var wallet = new Wallet(user.Id);
        var biller = new Biller("test", "Test Biller", "test");
        var service = new BillerService(biller.Id, "Test service");
        var payment = new Payment(
            user.Id,
            wallet.Id,
            service.Id,
            Guid.NewGuid().ToString("N"),
            "request-hash",
            25m,
            1m);
        payment.ChangeStatus(PaymentStatus.FundsHeld);
        payment.ChangeStatus(PaymentStatus.SentToBiller);
        payment.ChangeStatus(finalStatus);
        var paymentEvent = new PaymentEvent(
            payment.Id,
            PaymentStatus.SentToBiller,
            finalStatus);

        db.AddRange(user, wallet, biller, service, payment, paymentEvent);
        await db.SaveChangesAsync();
        return (payment, user, paymentEvent);
    }

    private sealed class RecordingSender(
        NotificationChannel channel,
        bool shouldFail = false) : INotificationSender
    {
        public NotificationChannel Channel => channel;
        public int SendCount { get; private set; }
        public List<Guid> NotificationIds { get; } = [];

        public Task SendAsync(
            Guid notificationId,
            Guid userId,
            string message,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SendCount++;
            NotificationIds.Add(notificationId);
            if (shouldFail)
                throw new InvalidOperationException("Simulated delivery failure.");
            return Task.CompletedTask;
        }
    }
}
