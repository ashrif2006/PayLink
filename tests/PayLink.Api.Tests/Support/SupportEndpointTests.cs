using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PayLink.Api.Common;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Reconciliation;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Tests.Support;

/// <summary>UC-15 (US-20), UC-16 (US-25) and UC-17: the support and operations endpoints.</summary>
public sealed class SupportEndpointTests
{
    private static readonly Guid BillerServiceId = Guid.NewGuid();

    [Fact]
    public async Task SupportSearchesAPaymentByItsBillerReference()
    {
        await using var harness = await Harness.CreateAsync();
        var completed = await harness.CompletePaymentAsync("search-key");

        var result = await harness.PaymentsController(harness.SupportId)
            .Search(null, null, null, null, null, 0, CancellationToken.None);
        Assert.IsType<OkObjectResult>(result);

        var byReference = await harness.PaymentsController(harness.SupportId)
            .Search("ELC-payment", null, null, null, null, 0, CancellationToken.None);
        var payments = Assert.IsAssignableFrom<IReadOnlyList<PaymentResponse>>(
            Assert.IsType<OkObjectResult>(byReference).Value);

        Assert.Single(payments);
        Assert.Equal(completed.Payment.Id, payments[0].Id);
        Assert.Equal(PaymentStatus.Completed, payments[0].Status);
        Assert.Equal(4, payments[0].Events.Count);
    }

    [Fact]
    public async Task SupportFiltersByStatus()
    {
        await using var harness = await Harness.CreateAsync();
        await harness.CompletePaymentAsync("status-key");

        var result = await harness.PaymentsController(harness.SupportId)
            .Search(null, null, PaymentStatus.Refunded, null, null, 0, CancellationToken.None);

        var payments = Assert.IsAssignableFrom<IReadOnlyList<PaymentResponse>>(
            Assert.IsType<OkObjectResult>(result).Value);
        Assert.Empty(payments);
    }

    [Fact]
    public async Task ACustomerCannotSearchPayments()
    {
        await using var harness = await Harness.CreateAsync();

        var result = await harness.PaymentsController(harness.CustomerId)
            .Search(null, null, null, null, null, 0, CancellationToken.None);

        var forbidden = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task SupportOpensAndResolvesADisputeWithARefund()
    {
        await using var harness = await Harness.CreateAsync();
        var completed = await harness.CompletePaymentAsync("dispute-key");
        var disputes = harness.DisputesController(harness.SupportId);

        var opened = await disputes.Open(
            new OpenDisputeRequest(completed.Payment.Id, "Customer says the bill was already paid."),
            CancellationToken.None);
        var dispute = Assert.IsType<DisputeResponse>(
            Assert.IsType<ObjectResult>(opened).Value);
        Assert.Equal(DisputeStatus.Open, dispute.Status);

        var resolved = await disputes.Resolve(
            dispute.Id,
            new ResolveDisputeRequest(true, "Biller confirmed the double payment.", Refund: true),
            CancellationToken.None);

        var resolvedDispute = Assert.IsType<DisputeResponse>(
            Assert.IsType<OkObjectResult>(resolved).Value);
        Assert.Equal(DisputeStatus.Upheld, resolvedDispute.Status);

        var payment = await harness.Payments.GetAsync(harness.CustomerId, completed.Payment.Id);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal(100m, (await harness.Wallet.GetBalanceAsync(harness.CustomerId)).Available);
    }

    [Fact]
    public async Task ResolvingADisputeTwiceIsAConflict()
    {
        await using var harness = await Harness.CreateAsync();
        var completed = await harness.CompletePaymentAsync("double-dispute-key");
        var disputes = harness.DisputesController(harness.SupportId);
        var dispute = Assert.IsType<DisputeResponse>(Assert.IsType<ObjectResult>(
            await disputes.Open(
                new OpenDisputeRequest(completed.Payment.Id, "Wrong bill."),
                CancellationToken.None)).Value);
        await disputes.Resolve(
            dispute.Id,
            new ResolveDisputeRequest(false, "Bill is correct."),
            CancellationToken.None);

        var again = await disputes.Resolve(
            dispute.Id,
            new ResolveDisputeRequest(true, "Second look."),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(again);
    }

    [Fact]
    public async Task OperationsGeneratesAndReadsAReconciliationReport()
    {
        await using var harness = await Harness.CreateAsync();
        await harness.CompletePaymentAsync("reconciliation-key");
        var controller = harness.ReconciliationController(harness.OperationsId);

        var generated = await controller.Generate(null, CancellationToken.None);
        var report = Assert.IsType<ReconciliationReportResponse>(
            Assert.IsType<OkObjectResult>(generated).Value);

        var list = await controller.List(0, CancellationToken.None);
        Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<ReconciliationReportResponse>>(
            Assert.IsType<OkObjectResult>(list).Value));

        var single = await controller.Get(report.Id, CancellationToken.None);
        Assert.IsType<OkObjectResult>(single);

        var missing = await controller.Get(Guid.NewGuid(), CancellationToken.None);
        Assert.IsType<NotFoundObjectResult>(missing);
    }

    [Fact]
    public async Task ACustomerCannotReadReconciliationReports()
    {
        await using var harness = await Harness.CreateAsync();

        var result = await harness.ReconciliationController(harness.CustomerId)
            .List(0, CancellationToken.None);

        var forbidden = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
    }

    private sealed class Harness(
        AppDbContext db,
        Guid customerId,
        Guid supportId,
        Guid operationsId,
        WalletService wallet,
        PaymentService payments) : IAsyncDisposable
    {
        public AppDbContext Db { get; } = db;
        public Guid CustomerId { get; } = customerId;
        public Guid SupportId { get; } = supportId;
        public Guid OperationsId { get; } = operationsId;
        public WalletService Wallet { get; } = wallet;
        public PaymentService Payments { get; } = payments;

        public ValueTask DisposeAsync() => Db.DisposeAsync();

        public Task<PaymentProcessingResult> CompletePaymentAsync(string key)
            => Payments.ProcessAsync(
                CustomerId,
                key,
                new PaymentRequest(BillerServiceId, "account-123", 50m));

        public PaymentsController PaymentsController(Guid caller)
            => WithCaller(new PaymentsController(
                Payments,
                new UserService(Db),
                new TestEnvironment()), caller);

        public DisputesController DisputesController(Guid caller)
            => WithCaller(new DisputesController(
                new DisputeService(Db, Payments),
                new UserService(Db),
                new TestEnvironment()), caller);

        public ReconciliationController ReconciliationController(Guid caller)
            => WithCaller(new ReconciliationController(
                new ReconciliationService(Db),
                new UserService(Db),
                new TestEnvironment()), caller);

        private static T WithCaller<T>(T controller, Guid userId) where T : ControllerBase
        {
            var context = new DefaultHttpContext();
            context.Request.Headers["X-User-Id"] = userId.ToString();
            controller.ControllerContext = new ControllerContext { HttpContext = context };
            return controller;
        }

        public static async Task<Harness> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var db = new AppDbContext(options);

            var customer = new User("Test customer");
            var support = new User("Support", UserRole.Support);
            var operations = new User("Operations", UserRole.Operations);
            db.Users.AddRange(customer, support, operations);
            await db.SaveChangesAsync();

            var users = new UserService(db);
            var wallet = new WalletService(db, users);
            await wallet.TopUpAsync(customer.Id, 100m);

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Fees:CommissionRate"] = "0.40"
                })
                .Build();

            var payments = new PaymentService(
                db,
                users,
                wallet,
                new FakeBillerCatalog(),
                new FakeGatewayFactory(new FakeGateway()),
                new FakeFeeCalculator(2m),
                new FakeFraudChecker(new FraudResult(true)),
                new CommissionService(db, wallet, configuration),
                new UnitOfWork(db),
                NullLogger<PaymentService>.Instance);

            return new Harness(db, customer.Id, support.Id, operations.Id, wallet, payments);
        }
    }

    private sealed class FakeBillerCatalog : IBillerCatalog
    {
        public Task<IReadOnlyList<BillerServiceInfo>> ListServicesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<BillerServiceInfo>>(Array.Empty<BillerServiceInfo>());

        public Task<BillerServiceInfo?> FindServiceByBillerCodeAsync(string billerCode, CancellationToken ct = default)
            => Task.FromResult<BillerServiceInfo?>(null);

        public Task<Guid?> FindBillerIdOfServiceAsync(Guid billerServiceId, CancellationToken ct = default)
            => Task.FromResult<Guid?>(null);

        public Task<BillerServiceInfo?> FindServiceAsync(Guid billerServiceId, CancellationToken ct = default)
            => Task.FromResult<BillerServiceInfo?>(
                billerServiceId == BillerServiceId
                    ? new BillerServiceInfo(
                        BillerServiceId,
                        "electroco",
                        "ElectroCo",
                        "Electricity",
                        "REST",
                        "[]",
                        5m,
                        10000m)
                    : null);
    }

    private sealed class FakeGatewayFactory(IBillerGateway gateway) : IBillerGatewayFactory
    {
        public IBillerGateway Get(string billerId) => gateway;
    }

    private sealed class FakeGateway : IBillerGateway
    {
        public string BillerId => "electroco";

        public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
            => Task.FromResult(new BillInquiry(BillerId, accountNumber, 50m, null, false));

        public Task<BillPaymentResult> PayAsync(
            string accountNumber,
            decimal amount,
            string reference,
            CancellationToken ct = default)
            => Task.FromResult(new BillPaymentResult(true, "ELC-payment", null));
    }

    private sealed class FakeFeeCalculator(decimal fee) : IFeeCalculator
    {
        public Task<decimal> CalculateAsync(
            Guid billerServiceId,
            decimal amount,
            CancellationToken cancellationToken = default)
            => Task.FromResult(fee);
    }

    private sealed class FakeFraudChecker(FraudResult result) : IFraudChecker
    {
        public Task<FraudResult> CheckAsync(Guid userId, decimal amount, CancellationToken ct = default)
            => Task.FromResult(result);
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
