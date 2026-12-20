namespace PayLink.Api.Modules.Billers.Gateways;

/// <summary>
/// Picks the ElectroCo adapter from configuration (<c>Billers:ElectroCoVersion</c>). The rest of the
/// system only ever sees an <see cref="IBillerGateway"/> with <see cref="BillerCodes.ElectroCo"/>, so
/// switching versions is one setting and no other module changes.
/// </summary>
public static class ElectroCoGatewaySelector
{
    public const string V1 = "v1";
    public const string V2 = "v2";

    public static IBillerGateway Create(
        string? version,
        HttpClient http,
        string baseUrl,
        string? signingKey)
        => string.Equals(version?.Trim(), V2, StringComparison.OrdinalIgnoreCase)
            ? new ElectroCoGatewayV2(http, baseUrl, signingKey ?? string.Empty)
            : new ElectroCoGateway(http, baseUrl);
}
