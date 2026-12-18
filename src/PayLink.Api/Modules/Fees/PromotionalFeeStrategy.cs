namespace PayLink.Api.Modules.Fees;

public class PromotionalFeeStrategy : IFeeStrategy
{
    public string RuleType => "Promotional";

    public decimal Calculate(decimal amount, string config)
    {
        return 0m;
    }
}