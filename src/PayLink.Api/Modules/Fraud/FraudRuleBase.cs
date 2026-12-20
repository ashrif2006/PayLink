namespace PayLink.Api.Modules.Fraud;

/// <summary>
/// One link of the fraud chain. It runs its own rule and, only when the rule allows the payment,
/// hands the same context to the next link. The first rejection ends the chain.
/// </summary>
public abstract class FraudRuleBase : IFraudCheckHandler
{
    private IFraudCheckHandler? _next;

    /// <summary>The next link, or null when this is the last rule.</summary>
    public IFraudCheckHandler? Next => _next;

    public IFraudCheckHandler SetNext(IFraudCheckHandler next)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        return next;
    }

    public async Task<FraudResult> HandleAsync(FraudContext context, CancellationToken ct = default)
    {
        var result = await CheckAsync(context, ct);

        if (!result.IsAllowed || _next is null)
            return result;

        return await _next.HandleAsync(context, ct);
    }

    /// <summary>This link's own rule.</summary>
    protected abstract Task<FraudResult> CheckAsync(FraudContext context, CancellationToken ct);
}
