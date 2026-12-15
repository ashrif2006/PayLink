namespace PayLink.Api.Modules.Billers;

/// <summary>A biller company (ElectroCo, AquaCo, TopUpNet, NetCo). Owned by the Biller Catalog module.</summary>
public class Biller
{
    private readonly List<BillerService> _services = new();

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Protocol { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public IReadOnlyList<BillerService> Services => _services;

    private Biller() { } // EF Core

    public Biller(string code, string name, string protocol, bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Biller code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Biller name is required.", nameof(name));

        Id = Guid.NewGuid();
        Code = code.Trim().ToLowerInvariant();
        Name = name.Trim();
        Protocol = protocol?.Trim() ?? string.Empty;
        IsActive = isActive;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
