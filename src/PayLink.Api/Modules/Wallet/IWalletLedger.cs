namespace PayLink.Api.Modules.Wallet;

/// <summary>One recorded ledger movement, with the wallet balance after it.</summary>
public record LedgerMovement(
    Guid LedgerEntryId,
    Guid WalletId,
    LedgerEntryType EntryType,
    decimal Amount,
    decimal Available,
    decimal Held);

/// <summary>
/// Public interface of the Wallet module. Payment Processing reserves and settles money through
/// this and never touches Wallets or LedgerEntries itself (ADR-003).
/// </summary>
public interface IWalletLedger
{
    Task<WalletBalanceDto> GetBalanceAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Moves funds from available to held. Throws InvalidOperationException when the balance is short.</summary>
    Task<LedgerMovement> HoldAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default);

    /// <summary>Returns held funds to available (payment failed or was rejected after a hold).</summary>
    Task<LedgerMovement> ReleaseAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default);

    /// <summary>Turns a hold into a real debit (payment completed).</summary>
    Task<LedgerMovement> CaptureAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default);

    /// <summary>Returns a captured payment amount to the customer (US: refund workflow).</summary>
    Task<LedgerMovement> RefundAsync(Guid userId, decimal amount, Guid paymentId, string? reference = null, CancellationToken ct = default);

    Task<LedgerMovement> CreditCommissionAsync(Guid userId,decimal amount,Guid paymentId,CancellationToken ct = default);
}
