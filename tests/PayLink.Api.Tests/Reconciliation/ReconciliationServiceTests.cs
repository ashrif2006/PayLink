using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Reconciliation;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Tests.Reconciliation;

public sealed class ReconciliationServiceTests
{
    [Fact]
    public async Task Matching_completed_payment_and_wallet_entries_have_no_discrepancies()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var (payment, wallet) = await SeedPaymentAsync(db, PaymentStatus.Completed, date);
        AddSettlementEntries(db, wallet, payment, payment.TotalAmount, PaymentStatus.Completed);
        await db.SaveChangesAsync();

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);

        Assert.Empty(ReadDiscrepancies(report));
    }

    [Fact]
    public async Task Completed_payment_without_wallet_operations_reports_missing_ledger_entries()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        await SeedPaymentAsync(db, PaymentStatus.Completed, date);

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);
        var discrepancies = ReadDiscrepancies(report);

        Assert.Contains(discrepancies, item => item.Code == "MissingHold");
        Assert.Contains(discrepancies, item => item.Code == "MissingCapture");
    }

    [Fact]
    public async Task Ledger_entry_with_missing_payment_is_reported()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var user = new User("Test customer");
        var wallet = new Wallet(user.Id);
        var orphanedPaymentId = Guid.NewGuid();
        var deposit = wallet.Deposit(100m);
        var hold = wallet.Hold(20m, "orphan", orphanedPaymentId);
        db.AddRange(user, wallet, deposit, hold);
        await db.SaveChangesAsync();

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);

        Assert.Contains(ReadDiscrepancies(report), item => item.Code == "LedgerEntryWithoutPayment");
    }

    [Fact]
    public async Task Settlement_amount_mismatch_is_reported()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var (payment, wallet) = await SeedPaymentAsync(db, PaymentStatus.Completed, date);
        AddSettlementEntries(db, wallet, payment, payment.TotalAmount - 5m, PaymentStatus.Completed);
        await db.SaveChangesAsync();

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);

        Assert.Contains(ReadDiscrepancies(report), item => item.Code == "AmountMismatch");
    }

    [Fact]
    public async Task Unknown_payment_is_reported_without_changing_its_status()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var (payment, _) = await SeedPaymentAsync(db, PaymentStatus.Unknown, date);

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);

        Assert.Contains(ReadDiscrepancies(report), item => item.Code == "UnresolvedUnknownPayment");
        Assert.Equal(PaymentStatus.Unknown, (await db.Payments.SingleAsync()).Status);
    }

    [Fact]
    public async Task Daily_report_generation_is_repeatable_for_the_same_date()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var service = new ReconciliationService(db);

        var first = await service.GenerateDailyReportAsync(date);
        var second = await service.GenerateDailyReportAsync(date);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await db.ReconciliationReports.CountAsync());
    }

    [Fact]
    public async Task Incorrect_hold_amount_is_reported()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var (payment, wallet) = await SeedPaymentAsync(db, PaymentStatus.Completed, date);
        db.LedgerEntries.Add(wallet.Deposit(100m));
        db.LedgerEntries.Add(wallet.Hold(payment.TotalAmount - 5m, paymentId: payment.Id));
        db.LedgerEntries.Add(wallet.Capture(payment.TotalAmount - 5m, paymentId: payment.Id));
        await db.SaveChangesAsync();

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);

        Assert.Contains(ReadDiscrepancies(report), item => item.Code == "IncorrectHoldAmount");
    }

    [Fact]
    public async Task Failed_payment_without_release_is_reported_without_changing_status()
    {
        await using var db = CreateDbContext();
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        var (payment, wallet) = await SeedPaymentAsync(db, PaymentStatus.Failed, date);
        db.LedgerEntries.Add(wallet.Deposit(100m));
        db.LedgerEntries.Add(wallet.Hold(payment.TotalAmount, paymentId: payment.Id));
        await db.SaveChangesAsync();

        var report = await new ReconciliationService(db).GenerateDailyReportAsync(date);

        Assert.Contains(ReadDiscrepancies(report), item => item.Code == "MissingRelease");
        Assert.Equal(PaymentStatus.Failed, (await db.Payments.SingleAsync()).Status);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static async Task<(Payment Payment, Wallet Wallet)> SeedPaymentAsync(
        AppDbContext db,
        PaymentStatus finalStatus,
        DateOnly date)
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
            50m,
            5m);
        payment.ChangeStatus(PaymentStatus.FundsHeld);
        payment.ChangeStatus(PaymentStatus.SentToBiller);
        payment.ChangeStatus(finalStatus);
        var paymentEvent = new PaymentEvent(
            payment.Id,
            PaymentStatus.SentToBiller,
            finalStatus);

        db.AddRange(user, wallet, biller, service, payment, paymentEvent);
        db.Entry(payment).Property(p => p.CreatedAt).CurrentValue =
            date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(1);
        db.Entry(paymentEvent).Property(e => e.CreatedAt).CurrentValue =
            date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(1);
        await db.SaveChangesAsync();
        return (payment, wallet);
    }

    private static void AddSettlementEntries(
        AppDbContext db,
        Wallet wallet,
        Payment payment,
        decimal amount,
        PaymentStatus status)
    {
        db.LedgerEntries.Add(wallet.Deposit(100m));
        db.LedgerEntries.Add(wallet.Hold(amount, paymentId: payment.Id));
        db.LedgerEntries.Add(status == PaymentStatus.Completed
            ? wallet.Capture(amount, paymentId: payment.Id)
            : wallet.Release(amount, paymentId: payment.Id));
    }

    private static ReconciliationDiscrepancy[] ReadDiscrepancies(ReconciliationReport report)
        => JsonSerializer.Deserialize<ReconciliationDiscrepancy[]>(report.Discrepancies) ?? [];
}
