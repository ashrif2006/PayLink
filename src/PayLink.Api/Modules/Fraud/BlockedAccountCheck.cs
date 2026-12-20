using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fraud;

/// <summary>US-19: a blocked account cannot pay. A block that has expired is lifted on the way.</summary>
public class BlockedAccountCheck : FraudRuleBase
{
    protected override Task<FraudResult> CheckAsync(
        FraudContext context,
        CancellationToken ct)
    {
        var user = context.User;

        if (user.IsBlocked)
        {
            if (user.BlockedUntil == null ||
                user.BlockedUntil > DateTime.UtcNow)
            {
                return Task.FromResult(
                    new FraudResult(false, "Account is blocked."));
            }

            user.Unblock();
        }

        return Task.FromResult(new FraudResult(true));
    }
}
