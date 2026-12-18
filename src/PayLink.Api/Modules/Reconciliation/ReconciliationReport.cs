namespace PayLink.Api.Modules.Reconciliation;

/// <summary>
/// One daily reconciliation report for one biller (US-25). Discrepancies holds the mismatches
/// found against the biller's settlement file, as a JSON array.
/// </summary>
public class ReconciliationReport
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? BillerId { get; private set; }
    public DateOnly SettlementDate { get; private set; }
    public string Discrepancies { get; private set; } = "[]";
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    private ReconciliationReport() { } // EF Core

    public ReconciliationReport(DateOnly settlementDate, string discrepancies = "[]")
    {
        Id = Guid.NewGuid();
        SettlementDate = settlementDate;
        Discrepancies = string.IsNullOrWhiteSpace(discrepancies) ? "[]" : discrepancies;
        CreatedAt = DateTime.UtcNow;
    }

    public ReconciliationReport(Guid billerId, DateOnly settlementDate, string discrepancies = "[]")
    {
        if (billerId == Guid.Empty)
            throw new ArgumentException("Biller is required.", nameof(billerId));

        Id = Guid.NewGuid();
        BillerId = billerId;
        SettlementDate = settlementDate;
        Discrepancies = string.IsNullOrWhiteSpace(discrepancies) ? "[]" : discrepancies;
        CreatedAt = DateTime.UtcNow;
    }

    public void ReplaceDiscrepancies(string discrepancies)
        => Discrepancies = string.IsNullOrWhiteSpace(discrepancies) ? "[]" : discrepancies;
}
