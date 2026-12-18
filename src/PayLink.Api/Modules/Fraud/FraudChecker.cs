using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Fraud;

public class FraudChecker : IFraudChecker
{
    private readonly AppDbContext _db;
    private readonly IEnumerable<IFraudCheckHandler> _handlers;

    public FraudChecker(
        AppDbContext db,
        IEnumerable<IFraudCheckHandler> handlers)
    {
        _db = db;
        _handlers = handlers;
    }

    public async Task<FraudResult> CheckAsync(
        Guid userId,
        decimal amount,
        CancellationToken ct = default)
    {
        var user = await _db.Users
            .SingleOrDefaultAsync(u => u.Id == userId, ct);

        if (user == null)
            return new FraudResult(false, "User not found.");

        foreach (var handler in _handlers)
        {
            var result = await handler.CheckAsync(user, amount, ct);

            if (!result.IsAllowed)
            {
                await _db.SaveChangesAsync(ct);
                return result;
            }
        }

        await _db.SaveChangesAsync(ct);

        return new FraudResult(true);
    }
}