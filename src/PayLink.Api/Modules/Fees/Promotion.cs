namespace PayLink.Api.Modules.Fees;

/// <summary>A fee promotion on a biller: while active, the service fee is 0 EGP (US-16).</summary>
public class Promotion
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid BillerId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTime StartDate { get; private set; }
    public DateTime EndDate { get; private set; }

    private Promotion() { } // EF Core

    public Promotion(Guid billerId, string name, DateTime startDate, DateTime endDate)
    {
        if (billerId == Guid.Empty)
            throw new ArgumentException("Biller is required.", nameof(billerId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Promotion name is required.", nameof(name));
        if (endDate <= startDate)
            throw new ArgumentException("Promotion end date must be after its start date.", nameof(endDate));

        Id = Guid.NewGuid();
        BillerId = billerId;
        Name = name.Trim();
        StartDate = startDate;
        EndDate = endDate;
    }

    public bool IsActiveAt(DateTime utcNow) => utcNow >= StartDate && utcNow <= EndDate;
}
