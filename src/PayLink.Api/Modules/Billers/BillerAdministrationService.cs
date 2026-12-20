using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Billers;

public sealed class BillerAdministrationService(AppDbContext db) : IBillerAdministration
{
    public async Task<IReadOnlyList<BillerAdminEntry>> ListAllAsync(CancellationToken ct = default)
    {
        var billers = await db.Billers
            .AsNoTracking()
            .Include(b => b.Services)
            .OrderBy(b => b.Code)
            .ToListAsync(ct);

        return billers.Select(ToEntry).ToList();
    }

    public async Task<BillerAdminEntry> CreateBillerAsync(CreateBillerRequest request, CancellationToken ct = default)
    {
        if (request is null)
            throw new ArgumentException("A biller is required.", nameof(request));

        var code = (request.Code ?? string.Empty).Trim().ToLowerInvariant();
        if (await db.Billers.AnyAsync(b => b.Code == code, ct))
            throw new DuplicateBillerCodeException(code);

        var biller = new Biller(code, request.Name, request.Protocol);
        db.Billers.Add(biller);
        await db.SaveChangesAsync(ct);

        return ToEntry(biller);
    }

    public async Task<BillerAdminEntry> SetBillerActiveAsync(Guid billerId, bool isActive, CancellationToken ct = default)
    {
        var biller = await db.Billers
            .Include(b => b.Services)
            .SingleOrDefaultAsync(b => b.Id == billerId, ct)
            ?? throw new KeyNotFoundException($"Biller '{billerId}' was not found.");

        if (isActive)
            biller.Activate();
        else
            biller.Deactivate();

        await db.SaveChangesAsync(ct);
        return ToEntry(biller);
    }

    public async Task<BillerServiceAdminEntry> AddServiceAsync(
        Guid billerId,
        AddBillerServiceRequest request,
        CancellationToken ct = default)
    {
        if (request is null)
            throw new ArgumentException("A service is required.", nameof(request));

        var billerExists = await db.Billers.AnyAsync(b => b.Id == billerId, ct);
        if (!billerExists)
            throw new KeyNotFoundException($"Biller '{billerId}' was not found.");

        var service = new BillerService(
            billerId,
            request.Name,
            request.RequiredFields ?? "[]",
            request.MinAmount,
            request.MaxAmount);

        db.BillerServices.Add(service);
        await db.SaveChangesAsync(ct);

        return ToEntry(service);
    }

    public async Task<BillerServiceAdminEntry> UpdateServiceAsync(
        Guid billerServiceId,
        AddBillerServiceRequest request,
        CancellationToken ct = default)
    {
        if (request is null)
            throw new ArgumentException("A service is required.", nameof(request));

        var service = await db.BillerServices
            .SingleOrDefaultAsync(s => s.Id == billerServiceId, ct)
            ?? throw new KeyNotFoundException($"Biller service '{billerServiceId}' was not found.");

        service.Update(
            request.Name,
            request.RequiredFields ?? service.RequiredFields,
            request.MinAmount,
            request.MaxAmount);

        await db.SaveChangesAsync(ct);
        return ToEntry(service);
    }

    private static BillerAdminEntry ToEntry(Biller biller)
        => new(
            biller.Id,
            biller.Code,
            biller.Name,
            biller.Protocol,
            biller.IsActive,
            biller.Services
                .OrderBy(s => s.Name)
                .Select(ToEntry)
                .ToList());

    private static BillerServiceAdminEntry ToEntry(BillerService service)
        => new(
            service.Id,
            service.BillerId,
            service.Name,
            service.RequiredFields,
            service.MinAmount,
            service.MaxAmount);
}
