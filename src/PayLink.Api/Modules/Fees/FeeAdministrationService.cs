using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Fees;

public sealed class FeeAdministrationService(AppDbContext db) : IFeeAdministration
{
    private static readonly HashSet<string> SupportedRuleTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Fixed",
        "Percentage",
        "Tiered",
        "Promotion"
    };

    public async Task<IReadOnlyList<FeeRuleEntry>> ListRulesAsync(CancellationToken ct = default)
        => await (
                from rule in db.FeeRules.AsNoTracking()
                join service in db.BillerServices.AsNoTracking() on rule.BillerServiceId equals service.Id
                join biller in db.Billers.AsNoTracking() on service.BillerId equals biller.Id
                orderby biller.Code, service.Name
                select new FeeRuleEntry(
                    rule.Id,
                    rule.BillerServiceId,
                    biller.Code,
                    service.Name,
                    rule.RuleType,
                    rule.Config))
            .ToListAsync(ct);

    public async Task<FeeRuleEntry> SetRuleAsync(
        Guid billerServiceId,
        SetFeeRuleRequest request,
        CancellationToken ct = default)
    {
        if (request is null)
            throw new ArgumentException("A fee rule is required.", nameof(request));

        var ruleType = (request.RuleType ?? string.Empty).Trim();
        if (!SupportedRuleTypes.Contains(ruleType))
        {
            throw new ArgumentException(
                $"Rule type must be one of: {string.Join(", ", SupportedRuleTypes)}.");
        }

        var config = (request.Config ?? string.Empty).Trim();
        if (!IsJsonObject(config))
            throw new ArgumentException("Rule configuration must be a JSON object.");

        var service = await (
                from billerService in db.BillerServices.AsNoTracking()
                join biller in db.Billers.AsNoTracking() on billerService.BillerId equals biller.Id
                where billerService.Id == billerServiceId
                select new { billerService.Id, billerService.Name, biller.Code })
            .SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException($"Biller service '{billerServiceId}' was not found.");

        var rule = await db.FeeRules
            .SingleOrDefaultAsync(r => r.BillerServiceId == billerServiceId, ct);

        if (rule is null)
        {
            rule = new FeeRule(billerServiceId, ruleType, config);
            db.FeeRules.Add(rule);
        }
        else
        {
            rule.Replace(ruleType, config);
        }

        await db.SaveChangesAsync(ct);

        return new FeeRuleEntry(
            rule.Id,
            rule.BillerServiceId,
            service.Code,
            service.Name,
            rule.RuleType,
            rule.Config);
    }

    public async Task<IReadOnlyList<PromotionEntry>> ListPromotionsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        return await (
                from promotion in db.Promotions.AsNoTracking()
                join biller in db.Billers.AsNoTracking() on promotion.BillerId equals biller.Id
                orderby promotion.StartDate descending
                select new PromotionEntry(
                    promotion.Id,
                    promotion.BillerId,
                    biller.Code,
                    promotion.Name,
                    promotion.StartDate,
                    promotion.EndDate,
                    promotion.StartDate <= now && promotion.EndDate >= now))
            .ToListAsync(ct);
    }

    public async Task<PromotionEntry> CreatePromotionAsync(
        CreatePromotionRequest request,
        CancellationToken ct = default)
    {
        if (request is null)
            throw new ArgumentException("A promotion is required.", nameof(request));

        var biller = await db.Billers
            .AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == request.BillerId, ct)
            ?? throw new KeyNotFoundException($"Biller '{request.BillerId}' was not found.");

        var promotion = new Promotion(
            request.BillerId,
            request.Name,
            request.StartDate,
            request.EndDate);

        db.Promotions.Add(promotion);
        await db.SaveChangesAsync(ct);

        return new PromotionEntry(
            promotion.Id,
            promotion.BillerId,
            biller.Code,
            promotion.Name,
            promotion.StartDate,
            promotion.EndDate,
            promotion.IsActiveAt(DateTime.UtcNow));
    }

    public async Task DeletePromotionAsync(Guid promotionId, CancellationToken ct = default)
    {
        var promotion = await db.Promotions
            .SingleOrDefaultAsync(p => p.Id == promotionId, ct)
            ?? throw new KeyNotFoundException($"Promotion '{promotionId}' was not found.");

        db.Promotions.Remove(promotion);
        await db.SaveChangesAsync(ct);
    }

    private static bool IsJsonObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
