using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Billers;

/// <summary>Read-only access to the Billers and BillerServices tables owned by this module.</summary>
public class BillerCatalogRepository : IBillerCatalog
{
    private readonly AppDbContext _db;

    public BillerCatalogRepository(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<BillerServiceInfo>> ListServicesAsync(CancellationToken ct = default)
        => await Services()
            .OrderBy(s => s.BillerCode)
            .ThenBy(s => s.ServiceName)
            .ToListAsync(ct);

    public async Task<BillerServiceInfo?> FindServiceByBillerCodeAsync(string billerCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            return null;

        var code = billerCode.Trim().ToLowerInvariant();
        return await Services().FirstOrDefaultAsync(s => s.BillerCode == code, ct);
    }

    public async Task<BillerServiceInfo?> FindServiceAsync(Guid billerServiceId, CancellationToken ct = default)
        => billerServiceId == Guid.Empty
            ? null
            : await Services().FirstOrDefaultAsync(s => s.BillerServiceId == billerServiceId, ct);

    private IQueryable<BillerServiceInfo> Services()
        => from service in _db.BillerServices.AsNoTracking()
           join biller in _db.Billers.AsNoTracking() on service.BillerId equals biller.Id
           where biller.IsActive
           select new BillerServiceInfo(
               service.Id,
               biller.Code,
               biller.Name,
               service.Name,
               biller.Protocol,
               service.RequiredFields,
               service.MinAmount,
               service.MaxAmount);
}
