using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Billers;

/// <summary>Read-only access to the Billers and BillerServices tables owned by this module.</summary>
public class BillerCatalogRepository : IBillerCatalog
{
    private readonly AppDbContext _db;

    public BillerCatalogRepository(AppDbContext db) => _db = db;

    // Each query filters and orders on the Billers/BillerServices columns and builds the
    // BillerServiceInfo in the final projection. EF can translate that; it cannot translate a
    // Where/OrderBy that runs on top of an already projected BillerServiceInfo, which is what
    // these three methods used to do (they threw "could not be translated" on SQL Server).

    public async Task<IReadOnlyList<BillerServiceInfo>> ListServicesAsync(CancellationToken ct = default)
        => await (
                from service in _db.BillerServices.AsNoTracking()
                join biller in _db.Billers.AsNoTracking() on service.BillerId equals biller.Id
                where biller.IsActive
                orderby biller.Code, service.Name
                select new BillerServiceInfo(
                    service.Id,
                    biller.Code,
                    biller.Name,
                    service.Name,
                    biller.Protocol,
                    service.RequiredFields,
                    service.MinAmount,
                    service.MaxAmount))
            .ToListAsync(ct);

    public async Task<BillerServiceInfo?> FindServiceByBillerCodeAsync(string billerCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            return null;

        var code = billerCode.Trim().ToLowerInvariant();

        return await (
                from service in _db.BillerServices.AsNoTracking()
                join biller in _db.Billers.AsNoTracking() on service.BillerId equals biller.Id
                where biller.IsActive && biller.Code == code
                select new BillerServiceInfo(
                    service.Id,
                    biller.Code,
                    biller.Name,
                    service.Name,
                    biller.Protocol,
                    service.RequiredFields,
                    service.MinAmount,
                    service.MaxAmount))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Guid?> FindBillerIdOfServiceAsync(Guid billerServiceId, CancellationToken ct = default)
    {
        if (billerServiceId == Guid.Empty)
            return null;

        return await _db.BillerServices
            .AsNoTracking()
            .Where(service => service.Id == billerServiceId)
            .Select(service => (Guid?)service.BillerId)
            .SingleOrDefaultAsync(ct);
    }

    public async Task<BillerServiceInfo?> FindServiceAsync(Guid billerServiceId, CancellationToken ct = default)
    {
        if (billerServiceId == Guid.Empty)
            return null;

        return await (
                from service in _db.BillerServices.AsNoTracking()
                join biller in _db.Billers.AsNoTracking() on service.BillerId equals biller.Id
                where biller.IsActive && service.Id == billerServiceId
                select new BillerServiceInfo(
                    service.Id,
                    biller.Code,
                    biller.Name,
                    service.Name,
                    biller.Protocol,
                    service.RequiredFields,
                    service.MinAmount,
                    service.MaxAmount))
            .FirstOrDefaultAsync(ct);
    }
}
