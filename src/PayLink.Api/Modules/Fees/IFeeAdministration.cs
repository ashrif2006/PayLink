namespace PayLink.Api.Modules.Fees;

public sealed record FeeRuleEntry(
    Guid FeeRuleId,
    Guid BillerServiceId,
    string BillerCode,
    string ServiceName,
    string RuleType,
    string Config);

public sealed record PromotionEntry(
    Guid PromotionId,
    Guid BillerId,
    string BillerCode,
    string Name,
    DateTime StartDate,
    DateTime EndDate,
    bool IsActive);

public sealed record SetFeeRuleRequest(string RuleType, string Config);

public sealed record CreatePromotionRequest(
    Guid BillerId,
    string Name,
    DateTime StartDate,
    DateTime EndDate);

/// <summary>
/// US-16 / UC-13: an administrator manages the fee rule of each biller service and the promotions
/// that make the fee 0 EGP. The Fees and Commissions module owns these tables (ADR-003).
/// </summary>
public interface IFeeAdministration
{
    Task<IReadOnlyList<FeeRuleEntry>> ListRulesAsync(CancellationToken ct = default);

    /// <summary>Creates or replaces the single fee rule of a biller service.</summary>
    Task<FeeRuleEntry> SetRuleAsync(
        Guid billerServiceId,
        SetFeeRuleRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<PromotionEntry>> ListPromotionsAsync(CancellationToken ct = default);

    Task<PromotionEntry> CreatePromotionAsync(
        CreatePromotionRequest request,
        CancellationToken ct = default);

    Task DeletePromotionAsync(Guid promotionId, CancellationToken ct = default);
}
