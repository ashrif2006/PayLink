namespace PayLink.Api.Modules.Fees;

public interface IFeeStrategy
{
    string RuleType { get; }

    decimal Calculate(decimal amount, string config);
}