using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fraud;

public interface IFraudCheckHandler
{
    Task<FraudResult> CheckAsync(
        User user,
        decimal amount,
        CancellationToken ct = default);
}