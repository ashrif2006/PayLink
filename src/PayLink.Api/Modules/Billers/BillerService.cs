namespace PayLink.Api.Modules.Billers;

/// <summary>A service a biller offers (electricity, water, mobile top-up, internet).</summary>
public class BillerService
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid BillerId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>JSON array of the fields the biller needs for an inquiry, e.g. ["accountNumber"].</summary>
    public string RequiredFields { get; private set; } = "[]";

    public decimal MinAmount { get; private set; } = 5m;
    public decimal MaxAmount { get; private set; } = 10000m;

    private BillerService() { } // EF Core

    /// <summary>US-06: an administrator edits a service's name, input fields and amount limits.</summary>
    public void Update(string name, string requiredFields, decimal minAmount, decimal maxAmount)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Service name is required.", nameof(name));
        if (minAmount < 0)
            throw new ArgumentException("Minimum amount cannot be negative.", nameof(minAmount));
        if (maxAmount < minAmount)
            throw new ArgumentException("Maximum amount must be at least the minimum amount.", nameof(maxAmount));

        Name = name.Trim();
        RequiredFields = string.IsNullOrWhiteSpace(requiredFields) ? "[]" : requiredFields;
        MinAmount = minAmount;
        MaxAmount = maxAmount;
    }

    public BillerService(Guid billerId, string name, string requiredFields = "[]",
                         decimal minAmount = 5m, decimal maxAmount = 10000m)
    {
        if (billerId == Guid.Empty)
            throw new ArgumentException("Biller is required.", nameof(billerId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Service name is required.", nameof(name));
        if (minAmount < 0)
            throw new ArgumentException("Minimum amount cannot be negative.", nameof(minAmount));
        if (maxAmount < minAmount)
            throw new ArgumentException("Maximum amount must be at least the minimum amount.", nameof(maxAmount));

        Id = Guid.NewGuid();
        BillerId = billerId;
        Name = name.Trim();
        RequiredFields = string.IsNullOrWhiteSpace(requiredFields) ? "[]" : requiredFields;
        MinAmount = minAmount;
        MaxAmount = maxAmount;
    }
}
