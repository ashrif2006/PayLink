namespace PayLink.Api.Modules.Fraud;

public record FraudResult(bool IsAllowed, string? Reason = null);

public interface IFraudChecker
{
    Task<FraudResult> CheckAsync(
        Guid userId,
        decimal amount,
        CancellationToken ct = default);
}