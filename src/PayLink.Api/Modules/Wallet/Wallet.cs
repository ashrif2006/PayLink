namespace PayLink.Api.Modules.Wallet;

public class Wallet
{
    private readonly List<LedgerEntry> _entries = new();

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public string Currency { get; private set; } = "EGP";
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    // SQL Server rowversion: makes hold/capture safe when two payments hit the same wallet at once.
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    public IReadOnlyList<LedgerEntry> Entries => _entries;

    private Wallet() { } // EF Core

    public Wallet(Guid userId)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Currency = "EGP";
        CreatedAt = DateTime.UtcNow;
    }

    public decimal Held()
        => Sum(LedgerEntryType.Hold)
         - Sum(LedgerEntryType.Release)
         - Sum(LedgerEntryType.Capture);

    public decimal Available()
    {
        var credits = Sum(LedgerEntryType.Deposit)
                    + Sum(LedgerEntryType.Refund)
                    + Sum(LedgerEntryType.Commission);

        return credits - Sum(LedgerEntryType.Capture) - Held();
    }

    public LedgerEntry Deposit(decimal amount, string? reference = null)
        => Add(LedgerEntryType.Deposit, amount, reference, null);

    public LedgerEntry CreditCommission(
    decimal amount, Guid paymentId)
{
    if (paymentId == Guid.Empty)
        throw new ArgumentException(
            "Payment is required.", nameof(paymentId));

    return Add(
        LedgerEntryType.Commission,
        amount,
        "agent-commission",
        paymentId);
}

    public LedgerEntry Hold(decimal amount, string? reference = null, Guid? paymentId = null)
    {
        if (Available() < amount)
            throw new InvalidOperationException("Insufficient available balance to hold.");
        return Add(LedgerEntryType.Hold, amount, reference, paymentId);
    }

    public LedgerEntry Release(decimal amount, string? reference = null, Guid? paymentId = null)
    {
        if (Held() < amount)
            throw new InvalidOperationException("Insufficient held balance to release.");
        return Add(LedgerEntryType.Release, amount, reference, paymentId);
    }

    /// <summary>Returns a captured amount to the customer (a genuine refund, not a release).</summary>
    public LedgerEntry Refund(decimal amount, string? reference = null, Guid? paymentId = null)
        => Add(LedgerEntryType.Refund, amount, reference, paymentId);

    public LedgerEntry Capture(decimal amount, string? reference = null, Guid? paymentId = null)
    {
        if (Held() < amount)
            throw new InvalidOperationException("Insufficient held balance to capture.");
        return Add(LedgerEntryType.Capture, amount, reference, paymentId);
    }

    private LedgerEntry Add(LedgerEntryType type, decimal amount, string? reference, Guid? paymentId)
    {
        if (amount <= 0)
            throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

        var entry = new LedgerEntry(Id, type, amount, Currency, reference, paymentId);
        _entries.Add(entry);
        return entry;
    }

    private decimal Sum(LedgerEntryType type)
        => _entries.Where(e => e.EntryType == type).Sum(e => e.Amount);
}