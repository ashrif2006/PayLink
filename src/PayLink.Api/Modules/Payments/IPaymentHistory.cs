using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Payments;

/// <summary>
/// The read model other modules get from Payment Processing for payment facts (ADR-003). Fraud asks
/// how much a customer paid today and how many payments they started; it never reads Payments.
/// </summary>
public interface IPaymentHistory
{
    /// <summary>Sum of the amounts the customer paid on one UTC day, excluding rejected/failed/refunded payments.</summary>
    Task<decimal> SumAmountForDayAsync(Guid userId, DateTime dayUtc, CancellationToken ct = default);

    /// <summary>Number of payments the customer started at or after <paramref name="sinceUtc"/>.</summary>
    Task<int> CountCreatedSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken ct = default);
}

public sealed class PaymentHistoryRepository(AppDbContext db) : IPaymentHistory
{
    public async Task<decimal> SumAmountForDayAsync(Guid userId, DateTime dayUtc, CancellationToken ct = default)
    {
        var start = dayUtc.Date;
        var end = start.AddDays(1);

        return await db.Payments
            .AsNoTracking()
            .Where(p =>
                p.InitiatedByUserId == userId &&
                p.CreatedAt >= start &&
                p.CreatedAt < end &&
                p.Status != PaymentStatus.Rejected &&
                p.Status != PaymentStatus.Failed &&
                p.Status != PaymentStatus.Refunded)
            .SumAsync(p => p.Amount, ct);
    }

    public async Task<int> CountCreatedSinceAsync(Guid userId, DateTime sinceUtc, CancellationToken ct = default)
        => await db.Payments
            .AsNoTracking()
            .CountAsync(
                p => p.InitiatedByUserId == userId &&
                     p.CreatedAt >= sinceUtc &&
                     p.CreatedAt <= DateTime.UtcNow,
                ct);
}
