namespace PayLink.Api.Modules.Fraud;

/// <summary>
/// One rule in the fraud chain (Chain of Responsibility). A handler checks its own rule and, when
/// the payment is still allowed, forwards the context to the next handler.
/// </summary>
public interface IFraudCheckHandler
{
    Task<FraudResult> HandleAsync(FraudContext context, CancellationToken ct = default);

    /// <summary>Links the next rule and returns it, so rules can be chained in one expression.</summary>
    IFraudCheckHandler SetNext(IFraudCheckHandler next);
}

/// <summary>Convenience for callers that hold a user and an amount instead of a context.</summary>
public static class FraudCheckHandlerExtensions
{
    public static Task<FraudResult> CheckAsync(
        this IFraudCheckHandler handler,
        PayLink.Api.Modules.Users.User user,
        decimal amount,
        CancellationToken ct = default)
        => handler.HandleAsync(new FraudContext(user, amount), ct);
}
