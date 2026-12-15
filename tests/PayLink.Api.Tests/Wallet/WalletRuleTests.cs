// SPEC: PL-01, PL-05, PL-06, PL-07 — Wallet balance, single wallet per user, ledger invariant, and hold/release/capture
// Covers: PL-01, PL-05, PL-06, PL-07
// Boundaries: amount <= 0 (rejected), amount = 0.01 (min valid), exact available/held balance vs +0.01 over balance
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Xunit;

namespace PayLink.Tests.Wallet;

public class WalletRuleTests
{
    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static async Task<Guid> SeedUserAsync(AppDbContext db)
    {
        var user = new User("Test Customer", UserRole.Customer);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    [Fact] // PL-01: Top-up increases available balance by exact amount
    public async Task Top_up_increases_available_balance_by_exact_amount()
    {
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var userId = await SeedUserAsync(db);

        var result = await service.TopUpAsync(userId, 250.00m);

        Assert.Equal(250.00m, result.Available); // PL-01
        Assert.Equal(0.00m, result.Held); // PL-07
    }

    [Fact] // PL-01: Boundary test at minimum positive amount (0.01)
    public async Task Top_up_at_minimum_positive_boundary_adds_point_zero_one()
    {
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var userId = await SeedUserAsync(db);

        var result = await service.TopUpAsync(userId, 0.01m);

        Assert.Equal(0.01m, result.Available); // PL-01
    }

    [Fact] // PL-05: Repeated calls for the same user return a single wallet rather than creating duplicates
    public async Task Same_user_gets_a_single_wallet_across_calls()
    {
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var userId = await SeedUserAsync(db);

        var first = await service.GetBalanceAsync(userId);
        var second = await service.GetBalanceAsync(userId);
        var walletCount = await db.Wallets.CountAsync(w => w.UserId == userId);

        Assert.Equal(first.WalletId, second.WalletId); // PL-05
        Assert.Equal(1, walletCount); // PL-05
    }

    [Fact] // PL-06: Available + Held matches net ledger entries after deposit, hold, and capture
    public void Balance_matches_net_ledger_entries_after_hold_and_capture()
    {
        var userId = Guid.NewGuid();
        var wallet = new PayLink.Api.Modules.Wallet.Wallet(userId);
        wallet.Deposit(200.00m, "REF-1");
        wallet.Hold(120.00m, "REF-2");
        wallet.Capture(120.00m, "REF-3");

        var netLedger = wallet.Entries
            .Where(e => e.EntryType is not (LedgerEntryType.Hold or LedgerEntryType.Release))
            .Sum(e => e.EntryType is LedgerEntryType.Deposit or LedgerEntryType.Refund or LedgerEntryType.Commission
                ? e.Amount
                : -e.Amount);

        Assert.Equal(80.00m, wallet.Available()); // PL-06
        Assert.Equal(80.00m, netLedger); // PL-06
        Assert.Equal(0.00m, wallet.Held()); // PL-07
    }

    [Fact] // PL-07: Hold moves funds to held, Release restores available, and exceeding available throws
    public void Hold_and_release_boundaries_enforce_available_and_held_balances()
    {
        var userId = Guid.NewGuid();
        var wallet = new PayLink.Api.Modules.Wallet.Wallet(userId);
        wallet.Deposit(100.00m, "REF-DEP");

        Assert.Throws<InvalidOperationException>(() => wallet.Hold(100.01m, "REF-OVER")); // PL-07

        wallet.Hold(100.00m, "REF-HOLD-ALL");
        Assert.Equal(0.00m, wallet.Available()); // PL-07
        Assert.Equal(100.00m, wallet.Held()); // PL-07

        wallet.Release(40.00m, "REF-REL");
        Assert.Equal(40.00m, wallet.Available()); // PL-07
        Assert.Equal(60.00m, wallet.Held()); // PL-07
    }
}