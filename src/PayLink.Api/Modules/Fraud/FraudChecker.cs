using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Fraud;

/// <summary>
/// Entry point of the fraud module: loads the user, runs the chain of rules once, and saves any
/// account change a rule made (an expired block lifted, a velocity block applied).
/// </summary>
public class FraudChecker : IFraudChecker
{
    private readonly AppDbContext _db;
    private readonly IFraudCheckHandler? _chain;

    public FraudChecker(
        AppDbContext db,
        IEnumerable<IFraudCheckHandler> handlers)
    {
        _db = db;
        _chain = FraudChain.Build(handlers);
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

        var result = _chain is null
            ? new FraudResult(true)
            : await _chain.HandleAsync(new FraudContext(user, amount), ct);

        await _db.SaveChangesAsync(ct);

        return result;
    }
}
