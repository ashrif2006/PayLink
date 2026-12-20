using Microsoft.EntityFrameworkCore.Storage;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Fees;

public interface ICommissionService
{
    /// <summary>
    /// Credits the agent of a completed payment. Standalone use: the service opens its own
    /// transaction when the database is relational.
    /// </summary>
    Task CreditAsync(
        Payment payment,
        CancellationToken ct = default);

    /// <summary>
    /// Credits the agent inside a transaction the caller already owns (the payment settlement
    /// transaction). A null transaction means the caller has no relational transaction to share,
    /// so the work runs in the current unit of work.
    /// </summary>
    Task CreditAsync(
        Payment payment,
        IDbContextTransaction? transaction,
        CancellationToken ct = default);
}
