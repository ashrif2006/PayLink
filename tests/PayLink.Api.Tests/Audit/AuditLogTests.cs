using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using PayLink.Api.Data;
using PayLink.Api.Modules.Audit;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Microsoft.Extensions.Logging.Abstractions;

namespace PayLink.Api.Tests.Audit;

public sealed class AuditLogTests
{
    [Fact]
    public async Task Audit_writer_creates_a_contextual_record()
    {
        await using var db = CreateDbContext();
        var actor = new User("Audit actor", UserRole.Admin);
        db.Users.Add(actor);
        await db.SaveChangesAsync();
        var writer = new AuditLogWriter(db);

        await writer.RecordAsync(
            actor.Id,
            "Admin account update",
            "Account review",
            "User",
            Guid.NewGuid(),
            """{"changed":"blocked"}""");

        var auditLog = await db.AuditLogs.SingleAsync();
        Assert.Equal(actor.Id, auditLog.ActorId);
        Assert.Equal("Admin account update", auditLog.Action);
        Assert.Equal("User", auditLog.EntityType);
        Assert.Equal("""{"changed":"blocked"}""", auditLog.ContextInformation);
        Assert.NotEqual(default, auditLog.CreatedAt);
    }

    [Fact]
    public async Task Audit_records_cannot_be_modified_or_deleted()
    {
        await using var db = CreateDbContext();
        var auditLog = new AuditLog(null, "Payment created", entityType: "Payment", entityId: Guid.NewGuid());
        db.AuditLogs.Add(auditLog);
        await db.SaveChangesAsync();

        db.Entry(auditLog).Property(log => log.Action).CurrentValue = "Changed";
        db.Entry(auditLog).Property(log => log.Action).IsModified = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        db.Entry(auditLog).State = EntityState.Unchanged;
        db.AuditLogs.Remove(auditLog);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Payment_lifecycle_event_actor_is_null_and_initiator_is_context()
    {
        await using var db = CreateDbContext();
        var user = new User("Customer");
        var wallet = new Wallet(user.Id);
        var biller = new PayLink.Api.Modules.Billers.Biller("test", "Test", "test");
        var billerService = new PayLink.Api.Modules.Billers.BillerService(biller.Id, "Test");
        var payment = new Payment(user.Id, wallet.Id, billerService.Id, "key", "hash", 10m, 1m);
        payment.ChangeStatus(PaymentStatus.FundsHeld);
        var paymentEvent = new PaymentEvent(payment.Id, PaymentStatus.Initiated, PaymentStatus.FundsHeld);
        db.AddRange(user, wallet, biller, billerService, payment, paymentEvent);
        await db.SaveChangesAsync();
        var polling = new AuditEventPollingService(
            db,
            new AuditLogWriter(db),
            NullLogger<AuditEventPollingService>.Instance);

        await polling.ProcessBatchAsync();
        await polling.ProcessBatchAsync();

        var auditLog = await db.AuditLogs.SingleAsync(log =>
            log.SourceType == "PaymentEvent" && log.SourceRecordId == paymentEvent.Id);
        Assert.Null(auditLog.ActorId);
        Assert.Equal(payment.Id, auditLog.EntityId);

        using var context = JsonDocument.Parse(auditLog.ContextInformation!);
        Assert.Equal(
            user.Id,
            context.RootElement.GetProperty("InitiatedByUserId").GetGuid());
    }

    [Fact]
    public async Task Wallet_movement_without_payment_does_not_invent_an_actor()
    {
        await using var db = CreateDbContext();
        var user = new User("Customer");
        var wallet = new Wallet(user.Id);
        var entry = wallet.Deposit(100m);
        db.AddRange(user, wallet, entry);
        await db.SaveChangesAsync();
        var polling = new AuditEventPollingService(
            db,
            new AuditLogWriter(db),
            NullLogger<AuditEventPollingService>.Instance);

        await polling.ProcessBatchAsync();

        var auditLog = await db.AuditLogs.SingleAsync(log => log.SourceType == "LedgerEntry");
        Assert.Null(auditLog.ActorId);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }
}
