// Covers: US-01 customer registration - BASIC verification, the 5,000 EGP daily limit, the empty
// wallet created with the account, and the duplicate identity rejection.
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Xunit;

namespace PayLink.Tests.Users;

public class RegistrationTests
{
    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static IConfiguration CreateConfiguration()
        => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fraud:BasicDailyLimit"] = "5000"
            })
            .Build();

    private static AuthController CreateController(AppDbContext db)
    {
        var users = new UserService(db);
        var wallets = new WalletService(db, users);

        return new AuthController(users, wallets, CreateConfiguration());
    }

    [Fact] // US-01: a new customer is BASIC, gets the 5,000 limit and an empty wallet
    public async Task Register_creates_a_basic_customer_with_the_5000_limit_and_an_empty_wallet()
    {
        await using var db = CreateDbContext();
        var controller = CreateController(db);

        var response = await controller.Register(new RegisterRequest("Mona Adel"), CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(response.Result);
        var body = Assert.IsType<RegistrationResponse>(created.Value);

        Assert.NotEqual(Guid.Empty, body.UserId);
        Assert.Equal("Mona Adel", body.Name);
        Assert.Equal(UserRole.Customer, body.Role);
        Assert.Equal(VerificationLevel.Basic, body.VerificationLevel);
        Assert.Equal(5000m, body.DailyLimit);

        var user = await db.Users.SingleAsync(u => u.Id == body.UserId);
        Assert.Equal(VerificationLevel.Basic, user.VerificationLevel);

        var wallet = await new WalletService(db, new UserService(db)).GetBalanceAsync(body.UserId);
        Assert.Equal(0m, wallet.Available);
        Assert.Equal(0m, wallet.Held);
        Assert.Empty(await db.LedgerEntries.ToListAsync());
    }

    [Fact] // A second registration with the same name (any casing) is rejected with 409
    public async Task Register_rejects_a_duplicate_identity_with_conflict()
    {
        await using var db = CreateDbContext();
        var controller = CreateController(db);

        await controller.Register(new RegisterRequest("Mona Adel"), CancellationToken.None);

        var response = await controller.Register(new RegisterRequest("  mona adel "), CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(response.Result);
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [Theory] // A blank name cannot become a user
    [InlineData("")]
    [InlineData("   ")]
    public async Task Register_rejects_a_blank_name_with_bad_request(string name)
    {
        await using var db = CreateDbContext();
        var controller = CreateController(db);

        var response = await controller.Register(new RegisterRequest(name), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(response.Result);
        Assert.Equal(0, await db.Users.CountAsync());
    }

    [Fact] // The duplicate check must not stop two different customers from registering
    public async Task Register_accepts_two_different_customers()
    {
        await using var db = CreateDbContext();
        var controller = CreateController(db);

        await controller.Register(new RegisterRequest("Mona Adel"), CancellationToken.None);
        var response = await controller.Register(new RegisterRequest("Omar Tarek"), CancellationToken.None);

        Assert.IsType<CreatedResult>(response.Result);
        Assert.Equal(2, await db.Users.CountAsync());
        Assert.Equal(2, await db.Wallets.CountAsync());
    }
}
