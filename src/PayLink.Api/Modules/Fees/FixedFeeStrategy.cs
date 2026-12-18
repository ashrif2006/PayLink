using System.Text.Json;

namespace PayLink.Api.Modules.Fees;

public class FixedFeeStrategy : IFeeStrategy
{
    public string RuleType => "Fixed";

    public decimal Calculate(decimal amount, string config)
    {
        using var document = JsonDocument.Parse(config);

        return document.RootElement
            .GetProperty("amount")
            .GetDecimal();
    }
}