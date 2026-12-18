using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fraud;

public class BlockedAccountCheck : IFraudCheckHandler
{
    public Task<FraudResult> CheckAsync(
        User user,
        decimal amount,
        CancellationToken ct = default)
    {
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