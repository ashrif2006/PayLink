using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Reconciliation;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Tests.Reconciliation;

/// <summary>
/// US-25: the settlement file the biller sends is compared with PayLink's own records, and every
/// mismatch is flagged for support review.
/// </summary>
public sealed class SettlementFileReconciliationTests
{
    [Fact]
    public void AHeaderLineAndBlankLinesAreAccepted()
    {
        var records = SettlementFile.Parse("reference,status,amount\nELC-1,Paid,52.00\n\n");

        var record = Assert.Single(records);
        Assert.Equal("ELC-1", record.Reference);
        Assert.Equal("paid", record.Status);
        Assert.Equal(52.00m, record.Amount);
    }

    [Fact]
    public void AMalformedLineIsRefused()
    {
        Assert.Throws<ArgumentException>(() => SettlementFile.Parse("ELC-1,Paid"));
        Assert.Throws<ArgumentException>(() => SettlementFile.Parse("ELC-1,Paid,not-a-number"));
        Assert.Throws<ArgumentException>(() => SettlementFile.Parse("ELC-1,Settled,52.00"));
    }

    [Fact]
    public async Task AMatchingFileProducesNoDiscrepancies()
    {
        await using var db = CreateDb();
        var (biller, service) = await SeedBillerAsync(db);
        await SeedPaymentAsync(db, service.Id, "ELC-1", PaymentStatus.Completed);

        var report = await new ReconciliationService(db).ReconcileWithSettlementFileAsync(
            biller.Id,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "ELC-1,Paid,52.00");

        Assert.Empty(report.Discrepancies);
        Assert.Equal(biller.Id, report.BillerId);
    }

    [Fact]
    public async Task BillerSaysPaidWhilePayLinkSaysFailedIsFlagged()
    {
        await using var db = CreateDb();
        var (biller, service) = await SeedBillerAsync(db);
        await SeedPaymentAsync(db, service.Id, "ELC-2", PaymentStatus.Failed);

        var report = await new ReconciliationService(db).ReconcileWithSettlementFileAsync(
            biller.Id,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "ELC-2,Paid,52.00");

        var discrepancy = Assert.Single(report.Discrepancies);
        Assert.Equal("BillerPaidButPayLinkFailed", discrepancy.Code);
    }

    [Fact]
    public async Task APaymentMissingFromTheFileIsFlagged()
    {
        await using var db = CreateDb();
        var (biller, service) = await SeedBillerAsync(db);
        await SeedPaymentAsync(db, service.Id, "ELC-3", PaymentStatus.Completed);

        var report = await new ReconciliationService(db).ReconcileWithSettlementFileAsync(
            biller.Id,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "ELC-999,Paid,10.00");

        Assert.Contains(report.Discrepancies, d => d.Code == "PaymentMissingFromSettlementFile");
        Assert.Contains(report.Discrepancies, d => d.Code == "SettlementWithoutPayment");
    }

    [Fact]
    public async Task AnAmountMismatchIsFlagged()
    {
        await using var db = CreateDb();
        var (biller, service) = await SeedBillerAsync(db);
        await SeedPaymentAsync(db, service.Id, "ELC-4", PaymentStatus.Completed);

        var report = await new ReconciliationService(db).ReconcileWithSettlementFileAsync(
            biller.Id,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "ELC-4,Paid,40.00");

        Assert.Contains(report.Discrepancies, d => d.Code == "SettlementAmountMismatch");
    }

    [Fact]
    public async Task RunningTheSameFileTwiceKeepsOneReportPerBillerAndDay()
    {
        await using var db = CreateDb();
        var (biller, service) = await SeedBillerAsync(db);
        await SeedPaymentAsync(db, service.Id, "ELC-5", PaymentStatus.Completed);
        var service2 = new ReconciliationService(db);
        var date = DateOnly.FromDateTime(DateTime.UtcNow);

        await service2.ReconcileWithSettlementFileAsync(biller.Id, date, "ELC-5,Paid,52.00");
        await service2.ReconcileWithSettlementFileAsync(biller.Id, date, "ELC-5,Paid,52.00");

        Assert.Single(await db.ReconciliationReports.ToListAsync());
    }

    private static AppDbContext CreateDb()
        => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task<(Biller Biller, BillerService Service)> SeedBillerAsync(AppDbContext db)
    {
        var biller = new Biller("electroco", "ElectroCo", "JSON");
        var service = new BillerService(biller.Id, "Electricity");
        db.Billers.Add(biller);
        db.BillerServices.Add(service);
        await db.SaveChangesAsync();
        return (biller, service);
    }

    private static async Task SeedPaymentAsync(
        AppDbContext db,
        Guid billerServiceId,
        string billerReference,
        PaymentStatus status)
    {
        var user = new User("Test customer");
        db.Users.Add(user);
        var wallet = new Wallet(user.Id);
        db.Wallets.Add(wallet);

        var payment = new Payment(
            user.Id,
            wallet.Id,
            billerServiceId,
            Guid.NewGuid().ToString(),
            "request-hash",
            50m,
            2m);

        payment.ChangeStatus(PaymentStatus.FundsHeld);
        payment.ChangeStatus(PaymentStatus.SentToBiller);

        payment.SetBillerReference(billerReference);
        payment.ChangeStatus(status);

        db.Payments.Add(payment);
        await db.SaveChangesAsync();
    }
}
