using PayLink.Api.Modules.Fees;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class PercentageFeeStrategyTests
{
    [Theory]
    [InlineData(20, 1.00)]
    [InlineData(50, 1.00)]
    [InlineData(100, 1.50)]
    [InlineData(200, 3.00)]
    public void Calculate_ReturnsCorrectFee(
        int amount, double expectedFee)
    {
        // Arrange
        var strategy = new PercentageFeeStrategy();

        string config =
            "{\"percentage\":0.015,\"minFee\":1.00}";

        // Act
        decimal fee = strategy.Calculate(amount, config);

        // Assert
        Assert.Equal((decimal)expectedFee, fee);
    }
}