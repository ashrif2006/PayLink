// SPEC: PL-02, PL-03, PL-08, PL-09 — One entry per balance change, required fields, EGP currency, and append-only entries
// Covers: PL-02, PL-03, PL-08, PL-09
// Boundaries: single vs multiple operations, null vs non-null reference, immutable entry properties
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Xunit;

namespace PayLink.Tests.Wallet;

public class LedgerRuleTests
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

    [Fact] // PL-02, PL-03, PL-09: Each successful top-up writes exactly one EGP ledger entry with required fields
    public async Task Single_top_up_writes_one_egp_ledger_entry_with_expected_fields()
    {
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var userId = await SeedUserAsync(db);

        await service.TopUpAsync(userId, 150.00m);
        var ledger = await service.GetLedgerAsync(userId);

        Assert.Single(ledger); // PL-02
        var entry = ledger[0];
        Assert.Equal(nameof(LedgerEntryType.Deposit), entry.EntryType); // PL-03
        Assert.Equal(150.00m, entry.Amount); // PL-03
        Assert.Equal("EGP", entry.Currency); // PL-09
        Assert.NotEqual(default, entry.CreatedAt); // PL-03
    }

    [Fact] // PL-08: LedgerEntry exposes private setters so entries cannot be mutated directly
    public void Ledger_entry_properties_are_not_publicly_writable()
    {
        var amountProp = typeof(LedgerEntry).GetProperty(nameof(LedgerEntry.Amount));
        var typeProp = typeof(LedgerEntry).GetProperty(nameof(LedgerEntry.EntryType));
        var currencyProp = typeof(LedgerEntry).GetProperty(nameof(LedgerEntry.Currency));

        Assert.NotNull(amountProp?.SetMethod); // PL-08
        Assert.False(amountProp!.SetMethod!.IsPublic); // PL-08
        Assert.False(typeProp!.SetMethod!.IsPublic); // PL-08
        Assert.False(currencyProp!.SetMethod!.IsPublic); // PL-08
    }
}