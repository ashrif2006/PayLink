using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PayLink.Api.Data;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Payments;
using Xunit;

namespace PayLink.Api.Tests.Fraud;

public class DailyLimitCheckTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static DailyLimitCheck CreateHandler(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Fraud:BasicDailyLimit"] = "5000",
                    ["Fraud:VerifiedDailyLimit"] = "30000"
                })
            .Build();

        return new DailyLimitCheck(new PaymentHistoryRepository(db), config);
    }

    [Theory]
    [InlineData(4000, 500, true)]
    [InlineData(4900, 100, true)]
    [InlineData(4900, 200, false)]
    public async Task ChecksBasicDailyLimit(
        int previousAmount, int newAmount, bool expected)
    {
        await using var db = CreateDb();

        var user = new User("Test Customer");

        db.Users.Add(user);

        db.Payments.Add(new Payment(
            user.Id,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString(),
            "test-hash",
            previousAmount,
            0m));

        await db.SaveChangesAsync();

        var handler = CreateHandler(db);

        var result = await handler.CheckAsync(user, newAmount);

        Assert.Equal(expected, result.IsAllowed);
    }

    [Fact]
    public async Task AllowsPaymentWithinVerifiedLimit()
    {
        await using var db = CreateDb();

        var user = new User("Verified Customer");

        db.Users.Add(user);

        db.Entry(user)
            .Property(u => u.VerificationLevel)
            .CurrentValue = VerificationLevel.Verified;

        await db.SaveChangesAsync();

        var handler = CreateHandler(db);

        var result = await handler.CheckAsync(user, 10000m);

        Assert.True(result.IsAllowed);
    }
}