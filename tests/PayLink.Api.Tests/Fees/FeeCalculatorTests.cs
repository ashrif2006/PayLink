using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Fees;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class FeeCalculatorTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static FeeCalculator CreateCalculator(AppDbContext db)
    {
        return new FeeCalculator(db, new BillerCatalogRepository(db), new IFeeStrategy[]
        {
            new FixedFeeStrategy(),
            new PercentageFeeStrategy(),
            new TieredFeeStrategy(),
            new PromotionalFeeStrategy()
        });
    }

    private static async Task<BillerService> AddServiceAsync(
        AppDbContext db,
        string ruleType,
        string config)
    {
        var biller = new Biller(
            "testbiller", "Test Biller", "JSON");

        var service = new BillerService(
            biller.Id, "Test Service", "[]", 5m, 10000m);

        db.Billers.Add(biller);
        db.BillerServices.Add(service);

        db.FeeRules.Add(
            new FeeRule(service.Id, ruleType, config));

        await db.SaveChangesAsync();

        return service;
    }

    [Theory]
    [InlineData("Fixed",
        "{\"amount\":2.50}", 100, 2.50)]
    [InlineData("Percentage",
        "{\"percentage\":0.015,\"minFee\":1}", 200, 3)]
    [InlineData("Tiered",
        "{\"tiers\":[{\"upTo\":500,\"fee\":2},{\"upTo\":null,\"fee\":4}]}",
        600, 4)]
    public async Task CalculateAsync_SelectsCorrectStrategy(
        string ruleType, string config,
        int amount, double expectedFee)
    {
        await using var db = CreateDb();

        var service = await AddServiceAsync(
            db, ruleType, config);

        var calculator = CreateCalculator(db);

        decimal fee = await calculator.CalculateAsync(
            service.Id, amount);

        Assert.Equal((decimal)expectedFee, fee);
    }

    [Theory]
    [InlineData(-1, 1, 0)]
    [InlineData(-3, -1, 2.50)]
    [InlineData(1, 3, 2.50)]
    public async Task CalculateAsync_HandlesPromotionDates(
        int startDays, int endDays, double expectedFee)
    {
        await using var db = CreateDb();

        var service = await AddServiceAsync(
            db, "Fixed", "{\"amount\":2.50}");

        var now = DateTime.UtcNow;

        db.Promotions.Add(new Promotion(
            service.BillerId,
            "Test Promotion",
            now.AddDays(startDays),
            now.AddDays(endDays)));

        await db.SaveChangesAsync();

        var calculator = CreateCalculator(db);

        decimal fee = await calculator.CalculateAsync(
            service.Id, 100m);

        Assert.Equal((decimal)expectedFee, fee);
    }

    [Fact]
    public async Task CalculateAsync_RoundsFeeToTwoDecimals()
    {
        await using var db = CreateDb();

        var service = await AddServiceAsync(
            db, "Percentage",
            "{\"percentage\":0.015,\"minFee\":1}");

        var calculator = CreateCalculator(db);

        decimal fee = await calculator.CalculateAsync(
            service.Id, 101m);

        Assert.Equal(1.52m, fee);
    }

    [Fact]
    public async Task CalculateAsync_RejectsUnknownService()
    {
        await using var db = CreateDb();

        var calculator = CreateCalculator(db);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => calculator.CalculateAsync(
                Guid.NewGuid(), 100m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public async Task CalculateAsync_RejectsInvalidAmount(
        int amount)
    {
        await using var db = CreateDb();

        var calculator = CreateCalculator(db);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => calculator.CalculateAsync(
                Guid.NewGuid(), amount));
    }
}