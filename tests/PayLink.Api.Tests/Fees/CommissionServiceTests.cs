using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using PayLink.Api.Data;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class CommissionServiceTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(
                InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new AppDbContext(options);
    }

    private static CommissionService CreateService(AppDbContext db)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Fees:CommissionRate"] = "0.40"
                })
            .Build();

        var wallet = new WalletService(db, new UserService(db));

        return new CommissionService(db, wallet, configuration);
    }

    [Theory]
    [InlineData(5, 2)]
    [InlineData(2.50, 1)]
    [InlineData(10, 4)]
    public async Task CreditAsync_CalculatesCorrectCommission(
        double fee, double expected)
    {
        await using var db = CreateDb();

        var agent = new User("Test Agent", UserRole.Agent);
        db.Users.Add(agent);
        await db.SaveChangesAsync();

        var payment = new Payment(
            agent.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString(),
            "test-hash",
            100m,
            (decimal)fee,
            agent.Id);

        SetStatus(payment, PaymentStatus.Completed);

        var service = CreateService(db);

        await service.CreditAsync(payment);

        var entry = await db.CommissionEntries.SingleAsync();

        Assert.Equal((decimal)expected, entry.CommissionAmount);
        Assert.Equal(CommissionStatus.Credited, entry.Status);

        var wallet = new WalletService(db, new UserService(db));
        var balance = await wallet.GetBalanceAsync(agent.Id);

        Assert.Equal((decimal)expected, balance.Available);
    }

    [Theory]
    [InlineData(PaymentStatus.Initiated, true, 5)]
    [InlineData(PaymentStatus.Failed, true, 5)]
    [InlineData(PaymentStatus.Completed, false, 5)]
    [InlineData(PaymentStatus.Completed, true, 0)]
    public async Task CreditAsync_SkipsIneligiblePayments(
        PaymentStatus status, bool hasAgent, int fee)
    {
        await using var db = CreateDb();

        var payment = new Payment(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString(),
            "test-hash",
            100m,
            fee,
            hasAgent ? Guid.NewGuid() : null);

        if (status != PaymentStatus.Initiated)
            SetStatus(payment, status);

        var service = CreateService(db);

        await service.CreditAsync(payment);

        Assert.Empty(db.CommissionEntries);
        Assert.Empty(db.LedgerEntries);
    }

    [Fact]
    public async Task CreditAsync_DoesNotDuplicateCommission()
    {
        await using var db = CreateDb();

        var agent = new User("Test Agent", UserRole.Agent);
        db.Users.Add(agent);
        await db.SaveChangesAsync();

        var payment = new Payment(
            agent.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString(),
            "test-hash",
            100m,
            5m,
            agent.Id);

        SetStatus(payment, PaymentStatus.Completed);

        var service = CreateService(db);

        await service.CreditAsync(payment);
        await service.CreditAsync(payment);

        Assert.Single(db.CommissionEntries);

        var wallet = new WalletService(db, new UserService(db));
        var balance = await wallet.GetBalanceAsync(agent.Id);

        Assert.Equal(2m, balance.Available);
    }

    private static void SetStatus(Payment payment, PaymentStatus status)
    {
        if (status == PaymentStatus.Rejected)
        {
            payment.ChangeStatus(status);
            return;
        }

        payment.ChangeStatus(PaymentStatus.FundsHeld);
        if (status == PaymentStatus.FundsHeld)
            return;

        payment.ChangeStatus(PaymentStatus.SentToBiller);
        if (status is PaymentStatus.SentToBiller or PaymentStatus.Unknown)
        {
            if (status == PaymentStatus.Unknown)
                payment.ChangeStatus(status);
            return;
        }

        payment.ChangeStatus(status);
    }
}