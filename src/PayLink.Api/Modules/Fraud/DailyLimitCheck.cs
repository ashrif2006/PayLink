using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fraud;

/// <summary>US-19: the amount plus everything already paid today must stay under the daily limit.</summary>
public class DailyLimitCheck : FraudRuleBase
{
    private readonly IPaymentHistory _history;
    private readonly IConfiguration _configuration;

    public DailyLimitCheck(
        IPaymentHistory history,
        IConfiguration configuration)
    {
        _history = history;
        _configuration = configuration;
    }

    protected override async Task<FraudResult> CheckAsync(
        FraudContext context,
        CancellationToken ct)
    {
        var user = context.User;

        decimal limit =
            user.VerificationLevel == VerificationLevel.Verified
            ? _configuration.GetValue<decimal>("Fraud:VerifiedDailyLimit")
            : _configuration.GetValue<decimal>("Fraud:BasicDailyLimit");

        // ADR-003: the payment facts come from the Payments module, not from its table.
        decimal total = await _history.SumAmountForDayAsync(user.Id, DateTime.UtcNow, ct);

        if (total + context.Amount > limit)
        {
            return new FraudResult(
                false, "Daily payment limit exceeded.");
        }

        return new FraudResult(true);
    }
}
