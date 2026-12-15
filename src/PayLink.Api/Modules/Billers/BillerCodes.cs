namespace PayLink.Api.Modules.Billers;

/// <summary>
/// The biller codes shared by the seeded Billers rows and the IBillerGateway implementations.
/// One place, so a gateway and its catalog row cannot drift apart.
/// </summary>
public static class BillerCodes
{
    public const string ElectroCo = "electroco";
    public const string AquaCo = "aquaco";
    public const string TopUpNet = "topupnet";
    public const string NetCo = "netco";

    public static readonly IReadOnlyList<string> All = new[] { ElectroCo, AquaCo, TopUpNet, NetCo };
}
