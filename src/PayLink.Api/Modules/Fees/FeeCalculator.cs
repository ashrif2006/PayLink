using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;

namespace PayLink.Api.Modules.Fees;

public class FeeCalculator : IFeeCalculator
{
    private readonly AppDbContext _db;
    private readonly IBillerCatalog _billers;
    private readonly Dictionary<string, IFeeStrategy> _strategies;

    public FeeCalculator(
        AppDbContext db,
        IBillerCatalog billers,
        IEnumerable<IFeeStrategy> strategies)
    {
        _db = db;
        _billers = billers;

        _strategies = strategies.ToDictionary(
            s => s.RuleType,
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task<decimal> CalculateAsync(
        Guid billerServiceId,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));

        // ADR-003: the Biller Catalog module answers which biller owns the service.
        var billerId = await _billers.FindBillerIdOfServiceAsync(billerServiceId, cancellationToken);

        if (billerId is null)
            throw new KeyNotFoundException(
                "Biller service not found.");

        var now = DateTime.UtcNow;

        bool hasPromotion = await _db.Promotions
            .AnyAsync(
                p => p.BillerId == billerId &&
                     p.StartDate <= now &&
                     p.EndDate >= now,
                cancellationToken);

        if (hasPromotion)
        {
            return _strategies["Promotional"]
                .Calculate(amount, "{}");
        }

        var rule = await _db.FeeRules
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.BillerServiceId == billerServiceId,
                cancellationToken);

        if (rule == null)
            throw new InvalidOperationException(
                "Fee rule not found.");

        string ruleType = rule.RuleType;

        if (string.Equals(ruleType, "Promotion",
            StringComparison.OrdinalIgnoreCase))
        {
            ruleType = "Promotional";
        }

        if (!_strategies.TryGetValue(ruleType, out var strategy))
            throw new InvalidOperationException(
                $"Unsupported fee rule: {ruleType}");

        decimal fee = strategy.Calculate(amount, rule.Config);

        return Math.Round(
            fee, 2, MidpointRounding.AwayFromZero);
    }
}