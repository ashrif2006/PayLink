using PayLink.Api.Modules.Fees;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class TieredFeeStrategyTests
{
    [Theory]
    [InlineData(100, 2)]
    [InlineData(499, 2)]
    [InlineData(500, 2)]
    [InlineData(500.01, 4)]
    [InlineData(501, 4)]
    [InlineData(1000, 4)]
    public void Calculate_ReturnsCorrectTierFee(
        double amount, int expectedFee)
    {
        // Arrange
        var strategy = new TieredFeeStrategy();

        string config =
            "{\"tiers\":[{\"upTo\":500,\"fee\":2.00}," +
            "{\"upTo\":null,\"fee\":4.00}]}";

        // Act
        decimal fee = strategy.Calculate(
            (decimal)amount, config);

        // Assert
        Assert.Equal((decimal)expectedFee, fee);
    }
}