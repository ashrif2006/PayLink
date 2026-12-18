using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Fraud;

public class DailyLimitCheck : IFraudCheckHandler
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;

    public DailyLimitCheck(
        AppDbContext db,
        IConfiguration configuration)
    {
        _db = db;
        _configuration = configuration;
    }

    public async Task<FraudResult> CheckAsync(
        User user,
        decimal amount,
        CancellationToken ct = default)
    {
        decimal limit =
            user.VerificationLevel == VerificationLevel.Verified
            ? _configuration.GetValue<decimal>("Fraud:VerifiedDailyLimit")
            : _configuration.GetValue<decimal>("Fraud:BasicDailyLimit");

        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);

        decimal total = await _db.Payments
            .Where(p =>
                p.InitiatedByUserId == user.Id &&
                p.CreatedAt >= today &&
                p.CreatedAt < tomorrow &&
                p.Status != PaymentStatus.Rejected &&
                p.Status != PaymentStatus.Failed &&
                p.Status != PaymentStatus.Refunded)
            .SumAsync(p => p.Amount, ct);

        if (total + amount > limit)
        {
            return new FraudResult(
                false, "Daily payment limit exceeded.");
        }

        return new FraudResult(true);
    }
}