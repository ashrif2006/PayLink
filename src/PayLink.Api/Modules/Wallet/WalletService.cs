using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Wallet;

public record WalletBalanceDto(Guid WalletId, string Currency, decimal Available, decimal Held);

public sealed record LedgerEntryDto(
    Guid Id,
    string EntryType,
    decimal Amount,
    string Currency,
    string? Reference,
    DateTime CreatedAt);
public record TopUpRequest(decimal Amount);

public class WalletService : IWalletLedger
{
    // A concurrency clash is retried with a fresh read of the wallet, never with stale balances.
    private const int MaxMovementAttempts = 3;

    private readonly AppDbContext _db;
    private readonly IUserDirectory _users;

    public WalletService(AppDbContext db, IUserDirectory users)
    {
        _db = db;
        _users = users;
    }

    public async Task<Wallet> GetOrCreateAsync(Guid userId, CancellationToken ct = default)
    {
        var wallet = await _db.Wallets
        .Include(w => w.Entries)
        .FirstOrDefaultAsync(w => w.UserId == userId, ct);

        if (wallet is not null)
            return wallet;

        // PL-10: a wallet is only created for a user that exists, so the API answers 404 instead
        // of failing on the Wallets -> Users foreign key.
        if (!await _users.ExistsAsync(userId, ct))
            throw new UserNotFoundException(userId);

        wallet = new Wallet(userId);
        _db.Wallets.Add(wallet);

        try
        {
            await _db.SaveChangesAsync(ct);
            return wallet;
        }
        catch (DbUpdateException)
        {
            // Two first requests for the same user raced on the unique UserId index: use the winner.
            _db.ChangeTracker.Clear();

            var existing = await _db.Wallets
                .Include(w => w.Entries)
                .FirstOrDefaultAsync(w => w.UserId == userId, ct);

            if (existing is null)
                throw;

            return existing;
        }
    }

    public async Task<WalletBalanceDto> GetBalanceAsync(Guid userId, CancellationToken ct = default)
    {
        var wallet = await GetOrCreateAsync(userId, ct);
        return ToDto(wallet);
    }

    public async Task<IReadOnlyList<LedgerEntryDto>> GetLedgerAsync(Guid userId, CancellationToken ct = default)
    {
        var wallet = await GetOrCreateAsync(userId, ct);
        return wallet.Entries
        .OrderByDescending(e => e.CreatedAt).Select(e => new LedgerEntryDto(e.Id, e.EntryType.ToString()
        , e.Amount, e.Currency, e.Reference, e.CreatedAt))
        .ToList();
    }

    public async Task<WalletBalanceDto> TopUpAsync(Guid userId, decimal amount, CancellationToken ct = default)
    {
        // PL-04: a non-positive amount is rejected before any wallet or ledger work happens.
        if (amount <= 0)
            throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

        var wallet = await GetOrCreateAsync(userId, ct);

        var entry = wallet.Deposit(amount, "top-up");
        _db.LedgerEntries.Add(entry);

        await _db.SaveChangesAsync(ct);
        return ToDto(wallet);
    }

    public async Task<LedgerMovement> HoldAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default)
        => await ApplyMovementAsync(userId, wallet => wallet.Hold(amount, reference, paymentId), ct);

    public async Task<LedgerMovement> ReleaseAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default)
        => await ApplyMovementAsync(userId, wallet => wallet.Release(amount, reference, paymentId), ct);

    public async Task<LedgerMovement> CaptureAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default)
        => await ApplyMovementAsync(userId, wallet => wallet.Capture(amount, reference, paymentId), ct);
    
    public async Task<LedgerMovement> RefundAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default)
        => await ApplyMovementAsync(userId, wallet => wallet.Refund(amount, reference, paymentId), ct);

    public async Task<LedgerMovement> CreditCommissionAsync(Guid userId,decimal amount,Guid paymentId,CancellationToken ct = default)
    => await ApplyMovementAsync(userId,wallet => wallet.CreditCommission(amount, paymentId),ct);
    
    private async Task<LedgerMovement> ApplyMovementAsync(
        Guid userId,
        Func<Wallet, LedgerEntry> movement,
        CancellationToken ct)
    {
        if (movement is null)
            throw new ArgumentNullException(nameof(movement));

        for (var attempt = 1; ; attempt++)
        {
            var wallet = await GetOrCreateAsync(userId, ct);

            // The entity methods check the balance and throw when it is not enough.
            var entry = movement(wallet);
            _db.LedgerEntries.Add(entry);
            MarkWalletRowForConcurrencyCheck(wallet);

            try
            {
                await _db.SaveChangesAsync(ct);

                return new LedgerMovement(
                    entry.Id,
                    wallet.Id,
                    entry.EntryType,
                    entry.Amount,
                    wallet.Available(),
                    wallet.Held());
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxMovementAttempts)
            {
                // Someone else moved this wallet between our read and our write. Drop the stale
                // tracked state and read the wallet again, so Available() is checked on fresh data.
                _db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// A movement only inserts a ledger row, so the Wallets row itself would not be written and its
    /// RowVersion would never be compared. Marking one scalar property as modified makes EF send an
    /// UPDATE that carries the concurrency predicate, which is what actually protects the balance
    /// between the read and the write.
    /// </summary>
    private void MarkWalletRowForConcurrencyCheck(Wallet wallet)
    {
        var entry = _db.Entry(wallet);

        if (entry.State != EntityState.Unchanged)
            return;

        entry.Property(w => w.Currency).IsModified = true;
    }

    private static WalletBalanceDto ToDto(Wallet wallet)
=> new(wallet.Id, wallet.Currency, wallet.Available(), wallet.Held());
}
