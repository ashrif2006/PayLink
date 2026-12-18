using PayLink.Api.Modules.Fees;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class PromotionalFeeStrategyTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1000)]
    public void Calculate_ReturnsZeroFee(int amount)
    {
        // Arrange
        var strategy = new PromotionalFeeStrategy();
        string config = "{}";

        // Act
        decimal fee = strategy.Calculate(amount, config);

        // Assert
        Assert.Equal(0m, fee);
    }
}