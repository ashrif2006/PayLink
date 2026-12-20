using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Wallet;
using System.Data;

namespace PayLink.Api.Modules.Fees;

/// <summary>
/// US-17 / UC-11: an agent earns a share of the service fee on every completed payment it made on
/// behalf of a customer. The credit is idempotent per payment and always lands in the same
/// transaction as the payment settlement that triggered it.
/// </summary>
public class CommissionService : ICommissionService
{
    private readonly AppDbContext _db;
    private readonly IWalletLedger _wallet;
    private readonly decimal _commissionRate;

    public CommissionService(AppDbContext db, IWalletLedger wallet, IConfiguration configuration)
    {
        _db = db;
        _wallet = wallet;
        _commissionRate = configuration.GetValue<decimal>("Fees:CommissionRate");

        if (_commissionRate <= 0 || _commissionRate > 1)
            throw new InvalidOperationException("Invalid commission rate.");
    }

    public Task CreditAsync(Payment payment, CancellationToken ct = default)
        => CreditCoreAsync(payment, ownsTransaction: true, transaction: null, ct);

    public Task CreditAsync(Payment payment, IDbContextTransaction? transaction, CancellationToken ct = default)
        => CreditCoreAsync(payment, ownsTransaction: false, transaction, ct);

    private async Task CreditCoreAsync(
        Payment payment,
        bool ownsTransaction,
        IDbContextTransaction? transaction,
        CancellationToken ct)
    {
        if (payment.Status != PaymentStatus.Completed)
            return;

        if (!payment.AgentId.HasValue)
            return;

        var commission = Math.Round(
            payment.Fee * _commissionRate,
            2,
            MidpointRounding.AwayFromZero);

        if (commission <= 0)
            return;

        // Only a standalone call opens a transaction. Inside the payment settlement the caller's
        // transaction is reused: starting a second one on the same connection would throw.
        var ownTransaction = ownsTransaction && _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        try
        {
            if (await _db.CommissionEntries.AnyAsync(c => c.PaymentId == payment.Id, ct))
            {
                // A replay of an already settled payment must not pay the agent twice.
                if (ownTransaction is not null)
                    await ownTransaction.CommitAsync(ct);

                return;
            }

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

            if (ownTransaction is not null)
                await ownTransaction.CommitAsync(ct);
        }
        catch
        {
            if (ownTransaction is not null)
                await ownTransaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (ownTransaction is not null)
                await ownTransaction.DisposeAsync();
        }
    }
}
