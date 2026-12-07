namespace PayLink.Api.Modules.Billers;

public interface IBillerGatewayFactory
{
    IBillerGateway Get(string billerId);
}

public class BillerGatewayFactory : IBillerGatewayFactory
{
    private readonly Dictionary<string, IBillerGateway> _gateways;

    public BillerGatewayFactory(IEnumerable<IBillerGateway> gateways)
    {
        _gateways = gateways.ToDictionary(
            g => g.BillerId,
            StringComparer.OrdinalIgnoreCase);
    }

    public IBillerGateway Get(string billerId)
    {
        if (string.IsNullOrWhiteSpace(billerId))
            throw new ArgumentException("Biller ID is required.", nameof(billerId));

        return _gateways.TryGetValue(billerId, out var gateway)
            ? gateway
            : throw new KeyNotFoundException($"No gateway registered for biller '{billerId}'.");
    }
}