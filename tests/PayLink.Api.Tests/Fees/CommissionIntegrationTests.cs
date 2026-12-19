using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using PayLink.Api.Data;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Billers;
using Xunit;

namespace PayLink.Api.Tests.Fees;

public class CommissionIntegrationTests
{
    [SqlServerFact]
    public async Task CreditsCommissionOnlyOnceOnSqlServer()
    {
        var connectionString =
            Environment.GetEnvironmentVariable(
                "PAYLINK_TEST_CONNECTION");

        var builder = new SqlConnectionStringBuilder(
            connectionString!)
        {
            InitialCatalog = $"PayLinkCommissionTest_{Guid.NewGuid():N}"
        };

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using var db = new AppDbContext(options);

        try
        {
            await db.Database.MigrateAsync();

            var agent = new User("Test Agent", UserRole.Agent);
            db.Users.Add(agent);
            await db.SaveChangesAsync();

            var walletService = new WalletService(
                db, new UserService(db));

            await walletService.TopUpAsync(agent.Id, 100m);

            var wallet = await db.Wallets
                .SingleAsync(w => w.UserId == agent.Id);

            var billerService = await db.BillerServices
                .FirstAsync();

            var payment = new Payment(
                agent.Id,
                wallet.Id,
                billerService.Id,
                Guid.NewGuid().ToString(),
                "test-hash",
                100m,
                5m,
                agent.Id);

            payment.ChangeStatus(PaymentStatus.FundsHeld);
            payment.ChangeStatus(PaymentStatus.SentToBiller);
            payment.ChangeStatus(PaymentStatus.Completed);

            db.Payments.Add(payment);
            await db.SaveChangesAsync();

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Fees:CommissionRate"] = "0.40"
                    })
                .Build();

            var commissionService = new CommissionService(
                db, walletService, config);

            await commissionService.CreditAsync(payment);
            await commissionService.CreditAsync(payment);

            db.ChangeTracker.Clear();

            var entries = await db.CommissionEntries
                .Where(c => c.PaymentId == payment.Id)
                .ToListAsync();

            Assert.Single(entries);
            Assert.Equal(2m, entries[0].CommissionAmount);
            Assert.Equal(
                CommissionStatus.Credited,
                entries[0].Status);

            var balance = await walletService
                .GetBalanceAsync(agent.Id);

            Assert.Equal(102m, balance.Available);

            var ledgerEntries = await db.LedgerEntries
                .Where(e =>
                    e.PaymentId == payment.Id &&
                    e.EntryType == LedgerEntryType.Commission)
                .ToListAsync();

            Assert.Single(ledgerEntries);
            Assert.Equal(2m, ledgerEntries[0].Amount);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    // A real skip: without a database the test is reported as skipped, not as passed.
    // Same pattern as PaymentServiceTests.
    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")))
                Skip = "PAYLINK_TEST_CONNECTION is not configured.";
        }
    }
}