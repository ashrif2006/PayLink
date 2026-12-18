using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Wallet;
using System.Data;

namespace PayLink.Api.Modules.Fees;

public class CommissionService : ICommissionService
{
    private readonly AppDbContext _db;
    private readonly IWalletLedger _wallet;

    private readonly decimal CommissionRate;

public CommissionService(AppDbContext db,IWalletLedger wallet,IConfiguration configuration)
{_db = db;_wallet = wallet;
    CommissionRate = configuration
        .GetValue<decimal>("Fees:CommissionRate");

    if (CommissionRate <= 0 || CommissionRate > 1)
        throw new InvalidOperationException(
            "Invalid commission rate.");
}

    public async Task CreditAsync(Payment payment,CancellationToken ct = default)
    {
        if (payment.Status != PaymentStatus.Completed)
            return;

        if (!payment.AgentId.HasValue)
            return;

        decimal commission = Math.Round(
            payment.Fee * CommissionRate,
            2,
            MidpointRounding.AwayFromZero);

        if (commission <= 0)
            return;
        
        await using var transaction =await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var existing = await _db.CommissionEntries
            .AnyAsync(c => c.PaymentId == payment.Id, ct);

        if (existing)
            return;

        var entry = new CommissionEntry(
            payment.Id,
            payment.AgentId.Value,
            commission);

        await _wallet.CreditCommissionAsync(
            payment.AgentId.Value,
            commission,
            payment.Id,
            ct);

        entry.Credit();

        _db.CommissionEntries.Add(entry);

        await _db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
    }
}