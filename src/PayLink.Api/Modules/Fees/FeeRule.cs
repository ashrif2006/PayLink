namespace PayLink.Api.Modules.Fees;

/// <summary>
/// Fee rule for one biller service. RuleType picks the strategy (Fixed, Percentage, Tiered,
/// Promotion) and Config carries its parameters as JSON (US-16). Owned by Fees and Commissions.
/// </summary>
public class FeeRule
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid BillerServiceId { get; private set; }
    public string RuleType { get; private set; } = string.Empty;
    public string Config { get; private set; } = "{}";

    private FeeRule() { } // EF Core

    public FeeRule(Guid billerServiceId, string ruleType, string config)
    {
        if (billerServiceId == Guid.Empty)
            throw new ArgumentException("Biller service is required.", nameof(billerServiceId));
        if (string.IsNullOrWhiteSpace(ruleType))
            throw new ArgumentException("Rule type is required.", nameof(ruleType));
        if (string.IsNullOrWhiteSpace(config))
            throw new ArgumentException("Rule configuration is required.", nameof(config));

        Id = Guid.NewGuid();
        BillerServiceId = billerServiceId;
        RuleType = ruleType.Trim();
        Config = config.Trim();
    }

    /// <summary>US-16 / UC-13: an administrator changes the rule of a service.</summary>
    public void Replace(string ruleType, string config)
    {
        if (string.IsNullOrWhiteSpace(ruleType))
            throw new ArgumentException("Rule type is required.", nameof(ruleType));
        if (string.IsNullOrWhiteSpace(config))
            throw new ArgumentException("Rule configuration is required.", nameof(config));

        RuleType = ruleType.Trim();
        Config = config.Trim();
    }
}
