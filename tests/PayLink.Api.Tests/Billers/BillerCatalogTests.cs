// Covers: Biller Catalog - lookup by code, list services, amount limits and required fields,
// and the seeded catalog resolving the codes the biller gateways use.
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using Xunit;

namespace PayLink.Tests.Billers;

public class BillerCatalogTests
{
    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static async Task<AppDbContext> SeedCatalogAsync()
    {
        var db = CreateDbContext();

        var biller = new Biller("testco", "TestCo", "JSON");
        var service = new BillerService(biller.Id, "Electricity", "[\"accountNumber\"]", 5m, 10000m);

        db.Billers.Add(biller);
        db.BillerServices.Add(service);
        await db.SaveChangesAsync();

        return db;
    }

    [Fact]
    public async Task Find_by_biller_code_returns_the_service_with_its_limits()
    {
        await using var db = await SeedCatalogAsync();
        var catalog = new BillerCatalogRepository(db);

        var info = await catalog.FindServiceByBillerCodeAsync("testco");

        Assert.NotNull(info);
        Assert.Equal("testco", info!.BillerCode);
        Assert.Equal("TestCo", info.BillerName);
        Assert.Equal("Electricity", info.ServiceName);
        Assert.Equal("JSON", info.Protocol);
        Assert.Equal("[\"accountNumber\"]", info.RequiredFields);
        Assert.Equal(5m, info.MinAmount);
        Assert.Equal(10000m, info.MaxAmount);
    }

    [Fact]
    public async Task Find_by_biller_code_ignores_case_and_surrounding_spaces()
    {
        await using var db = await SeedCatalogAsync();
        var catalog = new BillerCatalogRepository(db);

        var info = await catalog.FindServiceByBillerCodeAsync("  TESTCO ");

        Assert.NotNull(info);
        Assert.Equal("testco", info!.BillerCode);
    }

    [Fact]
    public async Task Find_by_biller_code_returns_null_for_unknown_or_empty_codes()
    {
        await using var db = await SeedCatalogAsync();
        var catalog = new BillerCatalogRepository(db);

        Assert.Null(await catalog.FindServiceByBillerCodeAsync("doesnotexist"));
        Assert.Null(await catalog.FindServiceByBillerCodeAsync(""));
        Assert.Null(await catalog.FindServiceByBillerCodeAsync("   "));
    }

    [Fact]
    public async Task Find_by_service_id_returns_the_same_service_and_null_for_empty_id()
    {
        await using var db = await SeedCatalogAsync();
        var catalog = new BillerCatalogRepository(db);
        var byCode = await catalog.FindServiceByBillerCodeAsync("testco");

        var byId = await catalog.FindServiceAsync(byCode!.BillerServiceId);

        Assert.NotNull(byId);
        Assert.Equal(byCode.BillerServiceId, byId!.BillerServiceId);
        Assert.Null(await catalog.FindServiceAsync(Guid.Empty));
    }

    [Fact]
    public async Task List_services_includes_the_catalog_entry()
    {
        await using var db = await SeedCatalogAsync();
        var catalog = new BillerCatalogRepository(db);

        var services = await catalog.ListServicesAsync();

        Assert.Contains(services, s => s.BillerCode == "testco" && s.ServiceName == "Electricity");
    }

    [Fact]
    public async Task An_inactive_biller_is_not_served_by_the_catalog()
    {
        await using var db = await SeedCatalogAsync();
        var biller = await db.Billers.FirstAsync(b => b.Code == "testco");
        biller.Deactivate();
        await db.SaveChangesAsync();

        var catalog = new BillerCatalogRepository(db);

        Assert.Null(await catalog.FindServiceByBillerCodeAsync("testco"));
    }

    [Fact] // The seeded catalog must resolve every code the biller gateways use.
    public async Task Seeded_catalog_resolves_all_gateway_codes()
    {
        await using var db = CreateDbContext();

        // The in-memory provider only writes HasData rows when the database is created.
        await db.Database.EnsureCreatedAsync();

        var catalog = new BillerCatalogRepository(db);

        foreach (var code in BillerCodes.All)
        {
            var info = await catalog.FindServiceByBillerCodeAsync(code);

            Assert.NotNull(info);
            Assert.Equal(code, info!.BillerCode);
            Assert.False(string.IsNullOrWhiteSpace(info.RequiredFields));
            Assert.True(info.MinAmount > 0);
            Assert.True(info.MaxAmount >= info.MinAmount);
        }
    }
}
