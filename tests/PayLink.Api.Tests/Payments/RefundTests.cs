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
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Tests.Payments;

/// <summary>
/// A genuine refund: a completed payment returns the captured total to the customer's wallet and
/// becomes Refunded. Releasing a hold after a biller decline stays a release, never a refund.
/// </summary>
public sealed class RefundTests
{
    private static readonly Guid BillerServiceId = Guid.NewGuid();

    [Fact]
    public async Task RefundReturnsTheCapturedTotalAndMovesThePaymentToRefunded()
    {
        await using var harness = await Harness.CreateAsync();
        var completed = await harness.Service.ProcessAsync(
            harness.UserId,
            "refund-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m));

        Assert.Equal(PaymentStatus.Completed, completed.Payment.Status);
        Assert.Equal(48m, (await harness.Wallet.GetBalanceAsync(harness.UserId)).Available);

        var refunded = await harness.Service.RefundAsync(harness.UserId, completed.Payment.Id);

        Assert.Equal(PaymentStatus.Refunded, refunded.Status);
        Assert.Equal(PaymentStatus.Refunded, refunded.Events[^1].ToStatus);
        Assert.Equal(100m, (await harness.Wallet.GetBalanceAsync(harness.UserId)).Available);
        Assert.Equal(0m, (await harness.Wallet.GetBalanceAsync(harness.UserId)).Held);

        var refundEntries = await harness.Db.LedgerEntries
            .Where(e => e.PaymentId == completed.Payment.Id && e.EntryType == LedgerEntryType.Refund)
            .ToListAsync();
        Assert.Single(refundEntries);
        Assert.Equal(52m, refundEntries[0].Amount);
    }

    [Fact]
    public async Task AFailedPaymentIsNotRefundable()
    {
        await using var harness = await Harness.CreateAsync(billerAccepts: false);
        var failed = await harness.Service.ProcessAsync(
            harness.UserId,
            "failed-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m));

        Assert.Equal(PaymentStatus.Failed, failed.Payment.Status);

        await Assert.ThrowsAsync<PaymentNotRefundableException>(
            () => harness.Service.RefundAsync(harness.UserId, failed.Payment.Id));

        Assert.Empty(await harness.Db.LedgerEntries
            .Where(e => e.EntryType == LedgerEntryType.Refund)
            .ToListAsync());
    }

    [Fact]
    public async Task ASecondRefundIsRefusedAndMovesNoMoney()
    {
        await using var harness = await Harness.CreateAsync();
        var completed = await harness.Service.ProcessAsync(
            harness.UserId,
            "double-refund-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m));
        await harness.Service.RefundAsync(harness.UserId, completed.Payment.Id);

        await Assert.ThrowsAsync<PaymentNotRefundableException>(
            () => harness.Service.RefundAsync(harness.UserId, completed.Payment.Id));

        Assert.Equal(100m, (await harness.Wallet.GetBalanceAsync(harness.UserId)).Available);
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == completed.Payment.Id && e.EntryType == LedgerEntryType.Refund));
    }

    [Fact]
    public async Task RefundingAnUnknownPaymentIsRefused()
    {
        await using var harness = await Harness.CreateAsync();

        await Assert.ThrowsAsync<PaymentNotFoundException>(
            () => harness.Service.RefundAsync(harness.UserId, Guid.NewGuid()));
    }

    [Fact]
    public async Task RefundEndpointReturnsTheRefundedPayment()
    {
        await using var harness = await Harness.CreateAsync();
        var completed = await harness.Service.ProcessAsync(
            harness.UserId,
            "endpoint-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m));
        var controller = CreateController(harness.Service, harness.UserId, harness.Db);

        var result = await controller.Refund(completed.Payment.Id, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var payment = Assert.IsType<PaymentResponse>(ok.Value);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }

    [Fact]
    public async Task RefundEndpointAnswers409ForAPaymentThatIsNotCompleted()
    {
        await using var harness = await Harness.CreateAsync(billerAccepts: false);
        var failed = await harness.Service.ProcessAsync(
            harness.UserId,
            "endpoint-failed-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m));
        var controller = CreateController(harness.Service, harness.UserId, harness.Db);

        var result = await controller.Refund(failed.Payment.Id, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task RefundEndpointAnswers404ForAnUnknownPayment()
    {
        await using var harness = await Harness.CreateAsync();
        var controller = CreateController(harness.Service, harness.UserId, harness.Db);

        var result = await controller.Refund(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    private static PaymentsController CreateController(IPaymentService service, Guid userId, AppDbContext db)
    {
        var controller = new PaymentsController(service, new UserService(db), new TestWebHostEnvironment());
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-Id"] = userId.ToString();
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return controller;
    }

    private sealed class Harness(
        AppDbContext db,
        Guid userId,
        WalletService wallet,
        PaymentService service) : IAsyncDisposable
    {
        public AppDbContext Db { get; } = db;
        public Guid UserId { get; } = userId;
        public WalletService Wallet { get; } = wallet;
        public PaymentService Service { get; } = service;

        public ValueTask DisposeAsync() => Db.DisposeAsync();

        public static async Task<Harness> CreateAsync(bool billerAccepts = true)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var db = new AppDbContext(options);

            var user = new User("Test customer");
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var users = new UserService(db);
            var wallet = new WalletService(db, users);
            await wallet.TopUpAsync(user.Id, 100m);

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Fees:CommissionRate"] = "0.40"
                })
                .Build();

            var service = new PaymentService(
                db,
                users,
                wallet,
                new FakeBillerCatalog(),
                new FakeGatewayFactory(new FakeGateway(billerAccepts)),
                new FakeFeeCalculator(2m),
                new FakeFraudChecker(new FraudResult(true)),
                new CommissionService(db, wallet, configuration),
                new UnitOfWork(db),
                NullLogger<PaymentService>.Instance);

            return new Harness(db, user.Id, wallet, service);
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

    private sealed class FakeGateway(bool accepts) : IBillerGateway
    {
        public string BillerId => "electroco";

        public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
            => Task.FromResult(new BillInquiry(BillerId, accountNumber, 50m, null, false));

        public Task<BillPaymentResult> PayAsync(
            string accountNumber,
            decimal amount,
            string reference,
            CancellationToken ct = default)
            => Task.FromResult(accepts
                ? new BillPaymentResult(true, "ELC-payment", null)
                : new BillPaymentResult(false, "ELC-declined", "Biller declined"));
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

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "PayLink.Api.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
