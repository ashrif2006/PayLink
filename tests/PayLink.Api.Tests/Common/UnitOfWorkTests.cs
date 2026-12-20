using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PayLink.Api.Common;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Tests.Common;

public sealed class UnitOfWorkTests
{
    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task RunsTheOperationOnceAndCommitsItsWork()
    {
        await using var db = CreateDb();
        var unitOfWork = new UnitOfWork(db);
        var calls = 0;

        await unitOfWork.ExecuteInTransactionAsync(async transaction =>
        {
            calls++;
            db.Users.Add(new User("Inside the transaction"));
            await db.SaveChangesAsync();
        });

        Assert.Equal(1, calls);
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [Fact]
    public async Task PassesNoTransactionWhenTheProviderHasNone()
    {
        // The in-memory provider has no relational transaction; the operation must still run.
        await using var db = CreateDb();
        var unitOfWork = new UnitOfWork(db);
        var sawNull = false;

        await unitOfWork.ExecuteInTransactionAsync(transaction =>
        {
            sawNull = transaction is null;
            return Task.CompletedTask;
        });

        Assert.True(sawNull);
    }

    [Fact]
    public async Task RethrowsTheFailureOfTheOperation()
    {
        await using var db = CreateDb();
        var unitOfWork = new UnitOfWork(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => unitOfWork.ExecuteInTransactionAsync(_ =>
                throw new InvalidOperationException("Simulated failure.")));
    }

    [Fact]
    public async Task RejectsAMissingOperation()
    {
        await using var db = CreateDb();
        var unitOfWork = new UnitOfWork(db);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => unitOfWork.ExecuteInTransactionAsync(null!));
    }
}
