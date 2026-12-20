using Microsoft.EntityFrameworkCore.Storage;

namespace PayLink.Api.Common;

/// <summary>
/// One transaction boundary for a business operation. The operation gets the transaction so work
/// that must be atomic (payment + wallet + commission) can join it instead of opening its own.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Runs <paramref name="operation"/> in one database transaction and commits it when the
    /// operation succeeds. The transaction is null for providers without relational transactions
    /// (the in-memory provider used by tests), and the operation still runs.
    /// </summary>
    Task ExecuteInTransactionAsync(
        Func<IDbContextTransaction?, Task> operation,
        CancellationToken ct = default);
}
