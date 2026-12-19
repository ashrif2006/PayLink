// Integration test for the wallet concurrency path (Wallets.RowVersion).
// Covers: two payments cannot both hold the same funds.
//
// It needs a real SQL Server, so it only runs when PAYLINK_TEST_CONNECTION holds a connection
// string for one. Without that variable the test is reported as skipped, not as passed.
//
// The assertion is deterministic (exactly one hold wins). Which way the loser fails depends on
// timing: if the two holds overlap it is DbUpdateConcurrencyException -> retry -> insufficient
// balance, otherwise it is the insufficient-balance check straight away. Both end in
// InvalidOperationException, which is what is asserted.
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Xunit;
using Xunit.Abstractions;

namespace PayLink.Tests.Wallet;

[Trait("Category", "Integration")]
public class WalletConcurrencyTests
{
    private const string ConnectionVariable = "PAYLINK_TEST_CONNECTION";
    private const decimal HoldAmount = 100.00m;

    private readonly ITestOutputHelper _output;

    public WalletConcurrencyTests(ITestOutputHelper output) => _output = output;

    [SqlServerFact]
    public async Task Two_parallel_holds_on_the_same_wallet_let_exactly_one_win()
    {
        // The attribute above skips this test when the variable is unset, so it is always set here.
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionVariable)!;

        var databaseName = "PayLinkTest_" + Guid.NewGuid().ToString("N");
        var databaseConnectionString = WithDatabase(serverConnectionString, databaseName);

        try
        {
            await CreateDatabaseAsync(serverConnectionString, databaseName);

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(databaseConnectionString)
                .Options;

            // Arrange: migrate the throwaway database, then one user with a wallet that holds
            // exactly enough for one hold and no more.
            Guid userId;
            Guid firstPaymentId;
            Guid secondPaymentId;

            await using (var setup = new AppDbContext(options))
            {
                await setup.Database.MigrateAsync();

                var user = new User("Concurrency Test User", UserRole.Customer);
                setup.Users.Add(user);
                await setup.SaveChangesAsync();

                var walletService = new WalletService(setup, new UserService(setup));
                await walletService.TopUpAsync(user.Id, HoldAmount);

                var wallet = await setup.Wallets.SingleAsync(w => w.UserId == user.Id);

                // LedgerEntries.PaymentId is a real foreign key to Payments, so a hold must reference
                // a payment that already exists. In the real flow PaymentService creates the payment
                // and then asks the wallet to hold its funds, so the two payments are created first.
                var biller = new Biller("concurrencytest", "Concurrency Test Biller", "JSON");
                setup.Billers.Add(biller);

                var billerService = new BillerService(biller.Id, "Electricity", "[\"accountNumber\"]", 5m, 10000m);
                setup.BillerServices.Add(billerService);

                var firstPayment = new Payment(
                    user.Id, wallet.Id, billerService.Id, Guid.NewGuid().ToString("N"), "hash-first", HoldAmount, 0m);
                var secondPayment = new Payment(
                    user.Id, wallet.Id, billerService.Id, Guid.NewGuid().ToString("N"), "hash-second", HoldAmount, 0m);

                setup.Payments.AddRange(firstPayment, secondPayment);
                await setup.SaveChangesAsync();

                userId = user.Id;
                firstPaymentId = firstPayment.Id;
                secondPaymentId = secondPayment.Id;
            }

            // Act: two holds of the full amount at the same moment, each on its own DbContext.
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var first = TryHoldAsync(options, userId, firstPaymentId, gate.Task);
            var second = TryHoldAsync(options, userId, secondPaymentId, gate.Task);

            gate.SetResult();
            var outcomes = await Task.WhenAll(first, second);

            // Assert: exactly one hold succeeded, and a failure says why it failed.
            var succeeded = outcomes.Where(o => o.Error is null).ToList();
            var failed = outcomes.Where(o => o.Error is not null).ToList();

            Assert.True(
                succeeded.Count == 1,
                $"Expected exactly one hold to succeed, but {succeeded.Count} succeeded and {failed.Count} failed. " +
                string.Join(" | ", failed.Select(f => $"{f.PaymentId}: {f.Error?.GetType().Name}: {f.Error?.Message}")));

            Assert.Single(failed);

            var failure = failed[0].Error!;
            Assert.IsType<InvalidOperationException>(failure);
            Assert.Contains("Insufficient available balance", failure.Message);

            // Assert: the wallet and the ledger agree with that outcome.
            await using (var verify = new AppDbContext(options))
            {
                var wallet = await verify.Wallets
                    .Include(w => w.Entries)
                    .SingleAsync(w => w.UserId == userId);

                Assert.Equal(0.00m, wallet.Available());
                Assert.Equal(HoldAmount, wallet.Held());

                var entries = await verify.LedgerEntries
                    .Where(e => e.WalletId == wallet.Id)
                    .ToListAsync();

                Assert.Equal(2, entries.Count); // one deposit + one hold, nothing from the loser
                Assert.Single(entries, e => e.EntryType == LedgerEntryType.Deposit);
                Assert.Single(entries, e => e.EntryType == LedgerEntryType.Hold);
                Assert.Equal(succeeded[0].PaymentId, entries.Single(e => e.EntryType == LedgerEntryType.Hold).PaymentId);
            }

            _output.WriteLine(
                $"Winner: payment {succeeded[0].PaymentId}. " +
                $"Loser: payment {failed[0].PaymentId} - {failure.GetType().Name}: {failure.Message}");
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await DropDatabaseAsync(serverConnectionString, databaseName);
        }
    }

    private static async Task<HoldOutcome> TryHoldAsync(
        DbContextOptions<AppDbContext> options,
        Guid userId,
        Guid paymentId,
        Task gate)
    {
        await using var db = new AppDbContext(options);
        var walletService = new WalletService(db, new UserService(db));

        await gate; // let both holds start together

        try
        {
            await walletService.HoldAsync(userId, HoldAmount, paymentId, "concurrency-test");
            return new HoldOutcome(paymentId, null);
        }
        catch (Exception ex)
        {
            return new HoldOutcome(paymentId, ex);
        }
    }

    private sealed record HoldOutcome(Guid PaymentId, Exception? Error);

    private static string WithDatabase(string connectionString, string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = databaseName
        };

        return builder.ConnectionString;
    }

    private static async Task CreateDatabaseAsync(string connectionString, string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE [{databaseName}]";
        await command.ExecuteNonQueryAsync();
    }

    private static async Task DropDatabaseAsync(string connectionString, string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };

        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $@"
IF DB_ID(N'{databaseName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{databaseName}];
END";
        await command.ExecuteNonQueryAsync();
    }

    // A real skip: without a database the test is reported as skipped, not as passed.
    // Same pattern as PaymentServiceTests.
    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
                Skip = $"{ConnectionVariable} is not configured.";
        }
    }
}
