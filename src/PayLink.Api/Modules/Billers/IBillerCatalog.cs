namespace PayLink.Api.Modules.Billers;

/// <summary>One biller service as the rest of the system sees it (Biller Catalog module).</summary>
public record BillerServiceInfo(
    Guid BillerServiceId,
    string BillerCode,
    string BillerName,
    string ServiceName,
    string Protocol,
    string RequiredFields,
    decimal MinAmount,
    decimal MaxAmount);

/// <summary>
/// Public interface of the Biller Catalog module. Payment Processing resolves the service (and its
/// amount limits and required fields) here, then asks IBillerGatewayFactory for the gateway of
/// <see cref="BillerServiceInfo.BillerCode"/>.
/// </summary>
public interface IBillerCatalog
{
    Task<IReadOnlyList<BillerServiceInfo>> ListServicesAsync(CancellationToken ct = default);

    /// <summary>Finds the service of a biller by its code (electroco, aquaco, topupnet, netco).</summary>
    Task<BillerServiceInfo?> FindServiceByBillerCodeAsync(string billerCode, CancellationToken ct = default);

    Task<BillerServiceInfo?> FindServiceAsync(Guid billerServiceId, CancellationToken ct = default);

    /// <summary>The biller that owns a service, for modules that key their own data on the biller.</summary>
    Task<Guid?> FindBillerIdOfServiceAsync(Guid billerServiceId, CancellationToken ct = default);
}
