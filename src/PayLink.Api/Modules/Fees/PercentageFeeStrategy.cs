using System.Text.Json;

namespace PayLink.Api.Modules.Fees;

public class PercentageFeeStrategy : IFeeStrategy
{
    public string RuleType => "Percentage";

    public decimal Calculate(decimal amount, string config)
    {
        using var document = JsonDocument.Parse(config);

        decimal percentage = document.RootElement
            .GetProperty("percentage").GetDecimal();

        decimal minFee = document.RootElement
            .GetProperty("minFee").GetDecimal();

        decimal fee = amount * percentage;

        return Math.Max(fee, minFee);
    }
}