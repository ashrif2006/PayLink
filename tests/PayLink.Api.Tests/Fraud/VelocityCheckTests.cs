using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PayLink.Api.Data;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Payments;
using Xunit;

namespace PayLink.Api.Tests.Fraud;

public class VelocityCheckTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static VelocityCheck CreateHandler(AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Fraud:MaxPayments"] = "5",
                    ["Fraud:WindowSeconds"] = "60",
                    ["Fraud:BlockMinutes"] = "10"
                })
            .Build();

        return new VelocityCheck(new PaymentHistoryRepository(db), config);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public async Task ChecksPaymentVelocity(
        int previousPayments, bool expected)
    {
        await using var db = CreateDb();

        var user = new User("Test Customer");
        db.Users.Add(user);

        for (int i = 0; i < previousPayments; i++)
        {
            db.Payments.Add(new Payment(
                user.Id,
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid().ToString(),
                "test-hash",
                100m,
                0m));
        }

        await db.SaveChangesAsync();

        var handler = CreateHandler(db);
        var before = DateTime.UtcNow;

        var result = await handler.CheckAsync(user, 100m);

        Assert.Equal(expected, result.IsAllowed);

        if (!expected)
        {
            Assert.True(user.IsBlocked);
            Assert.NotNull(user.BlockedUntil);

            Assert.InRange(
                user.BlockedUntil.Value,
                before.AddMinutes(10),
                DateTime.UtcNow.AddMinutes(10));
        }
        else
        {
            Assert.False(user.IsBlocked);
        }
    }
}