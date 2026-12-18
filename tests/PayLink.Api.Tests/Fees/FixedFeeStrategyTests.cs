using PayLink.Api.Modules.Fees;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class FixedFeeStrategyTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1000)]
    public void Calculate_ReturnsFixedFee(int amount)
    {
        // Arrange
        var strategy = new FixedFeeStrategy();
        string config = "{\"amount\":2.50}";

        // Act
        decimal fee = strategy.Calculate(amount, config);

        // Assert
        Assert.Equal(2.50m, fee);
    }
}