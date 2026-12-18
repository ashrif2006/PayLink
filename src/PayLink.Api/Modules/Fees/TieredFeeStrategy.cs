using System.Text.Json;

namespace PayLink.Api.Modules.Fees;

public class TieredFeeStrategy : IFeeStrategy
{
    public string RuleType => "Tiered";

    public decimal Calculate(decimal amount, string config)
    {
        using var document = JsonDocument.Parse(config);

        var tiers = document.RootElement.GetProperty("tiers");

        foreach (var tier in tiers.EnumerateArray())
        {
            var upTo = tier.GetProperty("upTo");
            decimal fee = tier.GetProperty("fee").GetDecimal();

            if (upTo.ValueKind == JsonValueKind.Null ||
                amount <= upTo.GetDecimal())
            {
                return fee;
            }
        }

        throw new InvalidOperationException(
            "No matching fee tier found.");
    }
}