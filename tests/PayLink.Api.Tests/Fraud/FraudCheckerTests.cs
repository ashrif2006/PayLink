using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PayLink.Api.Data;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;
using Xunit;

namespace PayLink.Api.Tests.Fraud;

public class FraudCheckerTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static FraudChecker CreateChecker(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Fraud:BasicDailyLimit"] = "5000",
                    ["Fraud:VerifiedDailyLimit"] = "30000",
                    ["Fraud:MaxPayments"] = "5",
                    ["Fraud:WindowSeconds"] = "60",
                    ["Fraud:BlockMinutes"] = "10"
                })
            .Build();

        IFraudCheckHandler[] handlers =
        {
            new BlockedAccountCheck(),
            new DailyLimitCheck(new PaymentHistoryRepository(db), config),
            new VelocityCheck(new PaymentHistoryRepository(db), config)
        };

        return new FraudChecker(db, handlers);
    }

    [Fact]
    public async Task AllowsPaymentWhenAllChecksPass()
    {
        await using var db = CreateDb();

        var user = new User("Test Customer");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var checker = CreateChecker(db);

        var result = await checker.CheckAsync(user.Id, 100m);

        Assert.True(result.IsAllowed);
        Assert.Null(result.Reason);
    }

    [Fact]
    public async Task StopsChainAtFirstRejection()
    {
        await using var db = CreateDb();

        var user = new User("Blocked Customer");
        user.Block();

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var checker = CreateChecker(db);

        var result = await checker.CheckAsync(user.Id, 6000m);

        Assert.False(result.IsAllowed);
        Assert.Equal("Account is blocked.", result.Reason);
    }
}