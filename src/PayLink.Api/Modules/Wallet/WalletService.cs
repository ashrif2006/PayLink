using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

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

public class WalletService
{
    private readonly AppDbContext _db;

    public WalletService(AppDbContext db) => _db = db;

    public async Task<Wallet> GetOrCreateAsync(Guid userId, CancellationToken ct = default)
    {
        var wallet = await _db.Wallets
        .Include(w => w.Entries)
        .FirstOrDefaultAsync(w => w.UserId == userId, ct);

        if (wallet is not null)
            return wallet;

        wallet = new Wallet(userId);
        _db.Wallets.Add(wallet);
        await _db.SaveChangesAsync(ct);
        return wallet;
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
        var wallet = await GetOrCreateAsync(userId, ct);

        var entry = wallet.Deposit(amount, "top-up");
        _db.LedgerEntries.Add(entry);

        await _db.SaveChangesAsync(ct);
        return ToDto(wallet);
    }
    private static WalletBalanceDto ToDto(Wallet wallet)
=> new(wallet.Id, wallet.Currency, wallet.Available(), wallet.Held());
}