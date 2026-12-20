using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Tests.Administration;

/// <summary>UC-12 (US-06) and UC-13 (US-16): the administrator endpoints and their effect on payments.</summary>
public sealed class AdministrationEndpointTests
{
    private static AppDbContext CreateDb()
        => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task<(User Admin, User Customer)> SeedUsersAsync(AppDbContext db)
    {
        var admin = new User("Admin", UserRole.Admin);
        var customer = new User("Customer");
        db.Users.AddRange(admin, customer);
        await db.SaveChangesAsync();
        return (admin, customer);
    }

    private static T WithCaller<T>(T controller, Guid userId) where T : ControllerBase
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-Id"] = userId.ToString();
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return controller;
    }

    private static AdminBillersController BillersController(AppDbContext db, Guid caller)
        => WithCaller(new AdminBillersController(
            new BillerAdministrationService(db),
            new UserService(db),
            new TestEnvironment()), caller);

    private static AdminFeesController FeesController(AppDbContext db, Guid caller)
        => WithCaller(new AdminFeesController(
            new FeeAdministrationService(db),
            new UserService(db),
            new TestEnvironment()), caller);

    private static IFeeCalculator FeeCalculator(AppDbContext db)
        => new FeeCalculator(db, new BillerCatalogRepository(db), new IFeeStrategy[]
        {
            new FixedFeeStrategy(),
            new PercentageFeeStrategy(),
            new TieredFeeStrategy(),
            new PromotionalFeeStrategy()
        });

    private static async Task<(BillerAdminEntry Biller, BillerServiceAdminEntry Service)> CreateBillerAsync(
        AdminBillersController controller)
    {
        var biller = Assert.IsType<BillerAdminEntry>(Assert.IsType<ObjectResult>(
            await controller.Create(
                new CreateBillerRequest("gasco", "GasCo", "JSON"),
                CancellationToken.None)).Value);

        var service = Assert.IsType<BillerServiceAdminEntry>(Assert.IsType<ObjectResult>(
            await controller.AddService(
                biller.BillerId,
                new AddBillerServiceRequest("Gas", "[]", 5m, 500m),
                CancellationToken.None)).Value);

        return (biller, service);
    }

    [Fact]
    public async Task AdminCreatesABillerAndItsService()
    {
        await using var db = CreateDb();
        var (admin, _) = await SeedUsersAsync(db);

        var (biller, service) = await CreateBillerAsync(BillersController(db, admin.Id));

        Assert.Equal("gasco", biller.Code);
        Assert.True(biller.IsActive);
        Assert.Equal("Gas", service.Name);
        Assert.Equal(500m, service.MaxAmount);
    }

    [Fact]
    public async Task ASecondBillerWithTheSameCodeIsAConflict()
    {
        await using var db = CreateDb();
        var (admin, _) = await SeedUsersAsync(db);
        var controller = BillersController(db, admin.Id);
        await controller.Create(new CreateBillerRequest("gasco", "GasCo", "JSON"), CancellationToken.None);

        var again = await controller.Create(
            new CreateBillerRequest("GASCO", "Gas Co", "JSON"),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(again);
    }

    [Fact]
    public async Task DisablingABillerRemovesItFromTheCustomerCatalog()
    {
        await using var db = CreateDb();
        var (admin, _) = await SeedUsersAsync(db);
        var controller = BillersController(db, admin.Id);
        var (biller, _) = await CreateBillerAsync(controller);

        var catalog = new BillerCatalogRepository(db);
        Assert.Single(await catalog.ListServicesAsync());

        await controller.Deactivate(biller.BillerId, CancellationToken.None);

        Assert.Empty(await catalog.ListServicesAsync());
    }

    [Fact]
    public async Task ACustomerCannotUseTheAdministratorEndpoints()
    {
        await using var db = CreateDb();
        var (_, customer) = await SeedUsersAsync(db);

        var result = await BillersController(db, customer.Id).List(CancellationToken.None);

        var forbidden = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task ChangingTheFeeRuleChangesWhatTheFeeCalculatorCharges()
    {
        await using var db = CreateDb();
        var (admin, _) = await SeedUsersAsync(db);
        var (_, service) = await CreateBillerAsync(BillersController(db, admin.Id));

        var rule = await FeesController(db, admin.Id).SetRule(
            service.BillerServiceId,
            new SetFeeRuleRequest("Fixed", "{\"amount\":7.50}"),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(rule);
        Assert.Equal(7.50m, await FeeCalculator(db).CalculateAsync(service.BillerServiceId, 100m));
    }

    [Fact]
    public async Task AnUnsupportedRuleTypeIsRefused()
    {
        await using var db = CreateDb();
        var (admin, _) = await SeedUsersAsync(db);

        var result = await FeesController(db, admin.Id).SetRule(
            Guid.NewGuid(),
            new SetFeeRuleRequest("Magic", "{}"),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task AnActivePromotionMakesTheFeeZero()
    {
        await using var db = CreateDb();
        var (admin, _) = await SeedUsersAsync(db);
        var (biller, service) = await CreateBillerAsync(BillersController(db, admin.Id));

        var fees = FeesController(db, admin.Id);
        await fees.SetRule(service.BillerServiceId, new SetFeeRuleRequest("Fixed", "{\"amount\":7.50}"), CancellationToken.None);
        await fees.CreatePromotion(
            new CreatePromotionRequest(
                biller.BillerId,
                "Launch week",
                DateTime.UtcNow.AddDays(-1),
                DateTime.UtcNow.AddDays(1)),
            CancellationToken.None);

        Assert.Equal(0m, await FeeCalculator(db).CalculateAsync(service.BillerServiceId, 100m));
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "PayLink.Api.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
