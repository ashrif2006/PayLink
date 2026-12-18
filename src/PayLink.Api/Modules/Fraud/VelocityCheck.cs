using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fraud;

public class VelocityCheck : IFraudCheckHandler
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;

    public VelocityCheck(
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
        int maxPayments =
            _configuration.GetValue<int>("Fraud:MaxPayments");

        int windowSeconds =
            _configuration.GetValue<int>("Fraud:WindowSeconds");

        int blockMinutes =
            _configuration.GetValue<int>("Fraud:BlockMinutes");

        var now = DateTime.UtcNow;
        var since = now.AddSeconds(-windowSeconds);

        int count = await _db.Payments.CountAsync(
            p => p.InitiatedByUserId == user.Id &&
                 p.CreatedAt >= since &&
                 p.CreatedAt <= now,
            ct);

        if (count >= maxPayments)
        {
            user.Block(now.AddMinutes(blockMinutes));

            return new FraudResult(
                false, "Too many payments. Account temporarily blocked.");
        }

        return new FraudResult(true);
    }
}