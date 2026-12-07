namespace PayLink.Api.Modules.Wallet;

public enum LedgerEntryType
{
    Deposit = 1,
    Hold = 2,
    Release = 3,
    Capture = 4,
    Refund = 5,
    Commission = 6
}

public class LedgerEntry
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid WalletId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public LedgerEntryType EntryType { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public string? Reference { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private LedgerEntry() { } // EF Core

    internal LedgerEntry(Guid walletId, LedgerEntryType entryType, decimal amount,
                         string currency, string? reference, Guid? paymentId)
    {
        Id = Guid.NewGuid();
        WalletId = walletId;
        EntryType = entryType;
        Amount = amount;
        Currency = currency;
        Reference = reference;
        PaymentId = paymentId;
        CreatedAt = DateTime.UtcNow;
    }
}