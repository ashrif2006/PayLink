// Covers: US-07 biller catalog listing and US-08 bill inquiry - active billers only, the service
// limits and required fields, the bill amount, the fee preview and the total payable.
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Billers.Gateways;
using PayLink.Api.Modules.Fees;
using Xunit;

namespace PayLink.Tests.Billers;

public class BillersControllerTests
{
    private static readonly Guid ElectroCoServiceId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid TopUpNetServiceId = Guid.Parse("20000000-0000-0000-0000-000000000003");

    private const string BillerBaseUrl = "http://biller.test";

    /// <summary>Answers like the mock biller: ElectroCo 100, TopUpNet 75, both outstanding.</summary>
    private sealed class BillerStubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.RequestUri!.AbsolutePath switch
            {
                "/electroco/inquiry" =>
                    "{\"account\":\"12345\",\"customerName\":\"Ahmed Ashraf\",\"amount\":100.00," +
                    "\"alreadyPaid\":false,\"status\":\"outstanding\",\"reason\":null}",
                "/topupnet/inquiry" => "topupnet|01000000000|75.00|0",
                var path => throw new InvalidOperationException($"The test stub does not answer '{path}'.")
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body)
            });
        }
    }

    private sealed class FakeWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "PayLink.Api";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>The seeded catalog and fee rules: the in-memory provider writes HasData rows on create.</summary>
    private static async Task<AppDbContext> CreateSeededDbContextAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static BillersController CreateController(
        AppDbContext db,
        bool withCaller = true,
        string environmentName = "Development")
    {
        var catalog = new BillerCatalogRepository(db);

        // The gateways make a real HTTP call now, so the controller test answers them with the same
        // fixtures the mock biller returns instead of reaching a live server.
        var http = new HttpClient(new BillerStubHandler());
        var gateways = new BillerGatewayFactory(new IBillerGateway[]
        {
            new ElectroCoGateway(http, BillerBaseUrl),
            new AquaCoGateway(http, BillerBaseUrl),
            new TopUpNetGateway(http, BillerBaseUrl),
            new NetCoGateway(http, BillerBaseUrl)
        });

        var fees = new FeeCalculator(db, new BillerCatalogRepository(db), new IFeeStrategy[]
        {
            new FixedFeeStrategy(),
            new PercentageFeeStrategy(),
            new TieredFeeStrategy(),
            new PromotionalFeeStrategy()
        });

        var httpContext = new DefaultHttpContext();
        if (withCaller)
            httpContext.Request.Headers["X-User-Id"] = Guid.NewGuid().ToString();

        return new BillersController(
            catalog,
            gateways,
            fees,
            new FakeWebHostEnvironment { EnvironmentName = environmentName })
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    [Fact] // US-07: every active biller, with its service, limits and required input fields
    public async Task List_returns_the_active_billers_with_their_services()
    {
        await using var db = await CreateSeededDbContextAsync();
        var controller = CreateController(db);

        var response = await controller.List(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var billers = Assert.IsAssignableFrom<IReadOnlyList<BillerCatalogEntry>>(ok.Value);

        Assert.Equal(4, billers.Count);
        Assert.Equal(
            new[] { BillerCodes.AquaCo, BillerCodes.ElectroCo, BillerCodes.NetCo, BillerCodes.TopUpNet },
            billers.Select(b => b.BillerCode).ToArray());

        foreach (var biller in billers)
        {
            var service = Assert.Single(biller.Services);
            Assert.False(string.IsNullOrWhiteSpace(service.RequiredFields));
            Assert.Equal(5m, service.MinAmount);
            Assert.Equal(10000m, service.MaxAmount);
        }

        var electroCo = billers.Single(b => b.BillerCode == BillerCodes.ElectroCo);
        Assert.Equal("ElectroCo", electroCo.BillerName);
        Assert.Equal("JSON", electroCo.Protocol);
        Assert.Equal("Electricity", electroCo.Services[0].ServiceName);
        Assert.Equal("[\"accountNumber\"]", electroCo.Services[0].RequiredFields);
    }

    [Fact] // US-07: a disabled biller disappears from the catalog
    public async Task List_hides_a_biller_that_is_not_active()
    {
        await using var db = await CreateSeededDbContextAsync();
        var netCo = await db.Billers.SingleAsync(b => b.Code == BillerCodes.NetCo);
        netCo.Deactivate();
        await db.SaveChangesAsync();

        var controller = CreateController(db);
        var response = await controller.List(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var billers = Assert.IsAssignableFrom<IReadOnlyList<BillerCatalogEntry>>(ok.Value);

        Assert.Equal(3, billers.Count);
        Assert.DoesNotContain(billers, b => b.BillerCode == BillerCodes.NetCo);
    }

    [Theory] // The caller comes from the dev-only header, as in the other controllers
    [InlineData(true, "Development", true)]
    [InlineData(false, "Development", false)]
    [InlineData(true, "Production", false)]
    public async Task Catalog_and_inquiry_need_the_development_caller(
        bool withCaller,
        string environmentName,
        bool expectedAuthorized)
    {
        await using var db = await CreateSeededDbContextAsync();
        var controller = CreateController(db, withCaller, environmentName);

        var list = await controller.List(CancellationToken.None);
        var inquiry = await controller.Inquiry(
            new BillInquiryRequest(ElectroCoServiceId, "12345"),
            CancellationToken.None);

        if (expectedAuthorized)
        {
            Assert.IsType<OkObjectResult>(list.Result);
            Assert.IsType<OkObjectResult>(inquiry.Result);
        }
        else
        {
            Assert.IsType<UnauthorizedResult>(list.Result);
            Assert.IsType<UnauthorizedResult>(inquiry.Result);
        }
    }

    [Fact] // US-08: bill amount, the fixed service fee and the total payable
    public async Task Inquiry_returns_the_bill_amount_the_fee_and_the_total()
    {
        await using var db = await CreateSeededDbContextAsync();
        var controller = CreateController(db);

        var response = await controller.Inquiry(
            new BillInquiryRequest(ElectroCoServiceId, " 12345 "),
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var inquiry = Assert.IsType<BillInquiryResponse>(ok.Value);

        Assert.Equal(BillerCodes.ElectroCo, inquiry.BillerCode);
        Assert.Equal("Electricity", inquiry.ServiceName);
        Assert.Equal("12345", inquiry.AccountNumber);
        Assert.Equal(100m, inquiry.BillAmount);
        Assert.Equal(2.50m, inquiry.Fee);
        Assert.Equal(102.50m, inquiry.TotalPayable);
        Assert.False(inquiry.AlreadyPaid);
    }

    [Fact] // US-08 and US-16: a percentage fee is rounded to piastres
    public async Task Inquiry_previews_a_percentage_fee()
    {
        await using var db = await CreateSeededDbContextAsync();
        var controller = CreateController(db);

        var response = await controller.Inquiry(
            new BillInquiryRequest(TopUpNetServiceId, "01000000000"),
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var inquiry = Assert.IsType<BillInquiryResponse>(ok.Value);

        Assert.Equal(75m, inquiry.BillAmount);
        Assert.Equal(1.13m, inquiry.Fee); // 1.5% of 75.00
        Assert.Equal(76.13m, inquiry.TotalPayable);
    }

    [Fact] // An unknown service is 404, not a 500 from the missing catalog row
    public async Task Inquiry_returns_not_found_for_an_unknown_service()
    {
        await using var db = await CreateSeededDbContextAsync();
        var controller = CreateController(db);

        var response = await controller.Inquiry(
            new BillInquiryRequest(Guid.NewGuid(), "12345"),
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(response.Result);
    }

    [Theory] // Missing input is 400
    [InlineData("00000000-0000-0000-0000-000000000000", "12345")]
    [InlineData("20000000-0000-0000-0000-000000000001", "")]
    [InlineData("20000000-0000-0000-0000-000000000001", "   ")]
    public async Task Inquiry_returns_bad_request_for_missing_input(string serviceId, string accountNumber)
    {
        await using var db = await CreateSeededDbContextAsync();
        var controller = CreateController(db);

        var response = await controller.Inquiry(
            new BillInquiryRequest(Guid.Parse(serviceId), accountNumber),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(response.Result);
    }

    [Fact] // A biller in the catalog with no gateway behind it is 503, like a payment would be
    public async Task Inquiry_returns_service_unavailable_when_the_biller_has_no_gateway()
    {
        await using var db = await CreateSeededDbContextAsync();

        var ghostCo = new Biller("ghostco", "GhostCo", "JSON");
        var ghostService = new BillerService(ghostCo.Id, "Gas", "[\"accountNumber\"]");
        db.Billers.Add(ghostCo);
        db.BillerServices.Add(ghostService);
        await db.SaveChangesAsync();

        var controller = CreateController(db);

        var response = await controller.Inquiry(
            new BillInquiryRequest(ghostService.Id, "12345"),
            CancellationToken.None);

        var result = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, result.StatusCode);
    }
}
