using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Fraud;

/// <summary>US-19: too many payments in a short window block the account for a while.</summary>
public class VelocityCheck : FraudRuleBase
{
    private readonly IPaymentHistory _history;
    private readonly IConfiguration _configuration;

    public VelocityCheck(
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

        int maxPayments =
            _configuration.GetValue<int>("Fraud:MaxPayments");

        int windowSeconds =
            _configuration.GetValue<int>("Fraud:WindowSeconds");

        int blockMinutes =
            _configuration.GetValue<int>("Fraud:BlockMinutes");

        var now = DateTime.UtcNow;
        var since = now.AddSeconds(-windowSeconds);

        // ADR-003: payment facts come from the Payments module.
        int count = await _history.CountCreatedSinceAsync(user.Id, since, ct);

        if (count >= maxPayments)
        {
            user.Block(now.AddMinutes(blockMinutes));

            return new FraudResult(
                false, "Too many payments. Account temporarily blocked.");
        }

        return new FraudResult(true);
    }
}
