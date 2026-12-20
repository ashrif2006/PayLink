using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Data.SqlClient;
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

public sealed class PaymentServiceTests
{
    private static readonly Guid BillerServiceId = Guid.NewGuid();

    [Fact]
    public async Task ProcessAsync_SuccessfullyCapturesFundsAndRecordsEveryTransition()
    {
        await using var harness = await CreateHarnessAsync();

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "success-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Completed, result.Payment.Status);
        Assert.Equal(50m, result.Payment.Amount);
        Assert.Equal(2m, result.Payment.Fee);
        Assert.Equal(52m, result.Payment.TotalAmount);
        Assert.Equal("ELC-payment", result.Payment.BillerReference);
        Assert.Equal(
            new[]
            {
                PaymentStatus.Initiated,
                PaymentStatus.FundsHeld,
                PaymentStatus.SentToBiller,
                PaymentStatus.Completed
            },
            result.Payment.Events.Select(e => e.ToStatus));

        var balance = await harness.Wallet.GetBalanceAsync(harness.UserId);
        Assert.Equal(48m, balance.Available);
        Assert.Equal(0m, balance.Held);
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == result.Payment.Id && e.EntryType == LedgerEntryType.Hold));
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == result.Payment.Id && e.EntryType == LedgerEntryType.Capture));

        var retrieved = await harness.Service.GetAsync(harness.UserId, result.Payment.Id);
        Assert.Equal(result.Payment.Id, retrieved.Id);
        Assert.Equal(PaymentStatus.Completed, retrieved.Status);
    }

    [Fact]
    public async Task GetAsync_OrdersSameTimestampEventsByTheirStateChain()
    {
        await using var harness = await CreateHarnessAsync();
        var balance = await harness.Wallet.GetBalanceAsync(harness.UserId);
        var payment = new Payment(
            harness.UserId,
            balance.WalletId,
            BillerServiceId,
            "same-timestamp-key",
            "request-hash",
            50m,
            2m);
        payment.ChangeStatus(PaymentStatus.FundsHeld);
        payment.ChangeStatus(PaymentStatus.SentToBiller);
        payment.ChangeStatus(PaymentStatus.Completed);
        harness.Db.Payments.Add(payment);

        var timestamp = DateTime.UtcNow;
        var eventsInReverseOrder = new[]
        {
            new PaymentEvent(payment.Id, PaymentStatus.SentToBiller, PaymentStatus.Completed),
            new PaymentEvent(payment.Id, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller),
            new PaymentEvent(payment.Id, PaymentStatus.Initiated, PaymentStatus.FundsHeld),
            new PaymentEvent(payment.Id, null, PaymentStatus.Initiated)
        };
        foreach (var paymentEvent in eventsInReverseOrder)
        {
            harness.Db.PaymentEvents.Add(paymentEvent);
            harness.Db.Entry(paymentEvent).Property(e => e.CreatedAt).CurrentValue = timestamp;
        }
        await harness.Db.SaveChangesAsync();

        var result = await harness.Service.GetAsync(harness.UserId, payment.Id);

        Assert.Equal(
            new[]
            {
                PaymentStatus.Initiated,
                PaymentStatus.FundsHeld,
                PaymentStatus.SentToBiller,
                PaymentStatus.Completed
            },
            result.Events.Select(e => e.ToStatus));
    }

    [Fact]
    public async Task ProcessAsync_InsufficientBalanceRejectsWithoutCallingBiller()
    {
        await using var harness = await CreateHarnessAsync(initialBalance: 10m);

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "insufficient-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Rejected, result.Payment.Status);
        Assert.Equal("Insufficient available wallet balance.", result.Payment.RejectReason);
        Assert.Equal(0, harness.Gateway.PayCount);
        Assert.Empty(await harness.Db.LedgerEntries
            .Where(e => e.EntryType == LedgerEntryType.Hold ||
                        e.EntryType == LedgerEntryType.Capture ||
                        e.EntryType == LedgerEntryType.Release)
            .ToListAsync());
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.Rejected },
            result.Payment.Events.Select(e => e.ToStatus));
    }

    [Fact]
    public async Task ProcessAsync_RejectsAnUnknownUser()
    {
        await using var harness = await CreateHarnessAsync();

        await Assert.ThrowsAsync<UserNotFoundException>(() =>
            harness.Service.ProcessAsync(Guid.NewGuid(), "invalid-user-key", CreateRequest()));

        Assert.Empty(await harness.Db.Payments.ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_RejectsAmountsOutsideConfiguredLimits()
    {
        await using var harness = await CreateHarnessAsync();

        await Assert.ThrowsAsync<PaymentValidationException>(() =>
            harness.Service.ProcessAsync(
                harness.UserId,
                "out-of-range-key",
                CreateRequest(amount: 4.99m)));

        Assert.Empty(await harness.Db.Payments.ToListAsync());
        Assert.Equal(0, harness.Gateway.PayCount);
    }

    [Fact]
    public async Task ProcessAsync_RejectsAnUnknownBillerService()
    {
        await using var harness = await CreateHarnessAsync(serviceExists: false);

        await Assert.ThrowsAsync<PaymentServiceNotFoundException>(() =>
            harness.Service.ProcessAsync(harness.UserId, "invalid-biller-key", CreateRequest()));

        Assert.Empty(await harness.Db.Payments.ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_BillerRejectionReleasesTheHoldExactlyOnce()
    {
        await using var harness = await CreateHarnessAsync(
            billerResult: new BillPaymentResult(false, "ELC-declined", "Payment declined."));

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "declined-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Failed, result.Payment.Status);
        Assert.Equal("The biller declined the payment.", result.Payment.RejectReason);
        Assert.Equal(
            new (PaymentStatus? From, PaymentStatus To)[]
            {
                (null, PaymentStatus.Initiated),
                (PaymentStatus.Initiated, PaymentStatus.FundsHeld),
                (PaymentStatus.FundsHeld, PaymentStatus.SentToBiller),
                (PaymentStatus.SentToBiller, PaymentStatus.Failed)
            },
            result.Payment.Events.Select(e => (e.FromStatus, e.ToStatus)));

        var balance = await harness.Wallet.GetBalanceAsync(harness.UserId);
        Assert.Equal(100m, balance.Available);
        Assert.Equal(0m, balance.Held);
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == result.Payment.Id && e.EntryType == LedgerEntryType.Hold));
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == result.Payment.Id && e.EntryType == LedgerEntryType.Release));
        Assert.Empty(await harness.Db.LedgerEntries
            .Where(e => e.PaymentId == result.Payment.Id && e.EntryType == LedgerEntryType.Capture)
            .ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_UncertainBillerOutcomeLeavesFundsHeld()
    {
        await using var harness = await CreateHarnessAsync(
            billerException: new TimeoutException("Gateway timed out."));

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "timeout-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Unknown, result.Payment.Status);
        Assert.Equal(
            new[]
            {
                PaymentStatus.Initiated,
                PaymentStatus.FundsHeld,
                PaymentStatus.SentToBiller,
                PaymentStatus.Unknown
            },
            result.Payment.Events.Select(e => e.ToStatus));

        var balance = await harness.Wallet.GetBalanceAsync(harness.UserId);
        Assert.Equal(48m, balance.Available);
        Assert.Equal(52m, balance.Held);
        Assert.Empty(await harness.Db.LedgerEntries
            .Where(e => e.PaymentId == result.Payment.Id &&
                        (e.EntryType == LedgerEntryType.Capture ||
                         e.EntryType == LedgerEntryType.Release))
            .ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_ReplaysAnIdenticalIdempotencyKeyWithoutChargingAgain()
    {
        await using var harness = await CreateHarnessAsync();

        var first = await harness.Service.ProcessAsync(
            harness.UserId,
            "replay-key",
            CreateRequest());
        var replay = await harness.Service.ProcessAsync(
            harness.UserId,
            "replay-key",
            CreateRequest());

        Assert.False(first.IsReplay);
        Assert.True(replay.IsReplay);
        Assert.Equal(first.Payment.Id, replay.Payment.Id);
        Assert.Equal(1, harness.Gateway.PayCount);
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == first.Payment.Id && e.EntryType == LedgerEntryType.Hold));
        Assert.Equal(1, await harness.Db.LedgerEntries.CountAsync(
            e => e.PaymentId == first.Payment.Id && e.EntryType == LedgerEntryType.Capture));
    }

    [Fact]
    public async Task ProcessAsync_RejectsAnIdempotencyKeyReusedWithDifferentPayload()
    {
        await using var harness = await CreateHarnessAsync();
        await harness.Service.ProcessAsync(harness.UserId, "conflict-key", CreateRequest());

        await Assert.ThrowsAsync<PaymentIdempotencyConflictException>(() =>
            harness.Service.ProcessAsync(
                harness.UserId,
                "conflict-key",
                CreateRequest(amount: 51m)));

        Assert.Equal(1, harness.Gateway.PayCount);
        Assert.Single(await harness.Db.Payments.ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_AllowsDifferentUsersToReuseAnIdempotencyKey()
    {
        await using var harness = await CreateHarnessAsync();
        var secondUser = new User("Second customer");
        harness.Db.Users.Add(secondUser);
        await harness.Db.SaveChangesAsync();
        await harness.Wallet.TopUpAsync(secondUser.Id, 100m);

        var first = await harness.Service.ProcessAsync(
            harness.UserId,
            "shared-user-key",
            CreateRequest());
        var second = await harness.Service.ProcessAsync(
            secondUser.Id,
            "shared-user-key",
            CreateRequest());

        Assert.NotEqual(first.Payment.Id, second.Payment.Id);
        Assert.False(second.IsReplay);
        Assert.Equal(2, await harness.Db.Payments.CountAsync());
        Assert.Equal(2, harness.Gateway.PayCount);
        Assert.Equal(48m, (await harness.Wallet.GetBalanceAsync(harness.UserId)).Available);
        Assert.Equal(48m, (await harness.Wallet.GetBalanceAsync(secondUser.Id)).Available);
    }

    [Fact]
    public async Task ProcessAsync_RejectsAnInvalidAgent()
    {
        await using var harness = await CreateHarnessAsync();

        await Assert.ThrowsAsync<PaymentValidationException>(() =>
            harness.Service.ProcessAsync(
                harness.UserId,
                "invalid-agent-key",
                new PaymentRequest(BillerServiceId, "account-123", 50m, harness.UserId)));

        Assert.Empty(await harness.Db.Payments.ToListAsync());
        Assert.Equal(0, harness.Gateway.PayCount);
    }

    [Fact]
    public async Task ProcessAsync_RecordsFraudRejectionWithoutHoldingFunds()
    {
        await using var harness = await CreateHarnessAsync(
            fraudResult: new FraudResult(false, "Account is blocked."));

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "fraud-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Rejected, result.Payment.Status);
        Assert.Equal("Account is blocked.", result.Payment.RejectReason);
        Assert.Equal(0, harness.Gateway.PayCount);
        Assert.Equal(100m, (await harness.Wallet.GetBalanceAsync(harness.UserId)).Available);
    }

    [Fact]
    public async Task ProcessAsync_CaptureFailureDoesNotClaimSuccessOrReleaseFunds()
    {
        await using var harness = await CreateHarnessAsync(failCapture: true);

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "capture-failure-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Unknown, result.Payment.Status);
        var balance = await harness.Wallet.GetBalanceAsync(harness.UserId);
        Assert.Equal(48m, balance.Available);
        Assert.Equal(52m, balance.Held);
        Assert.Empty(await harness.Db.LedgerEntries.Where(
            e => e.EntryType == LedgerEntryType.Capture ||
                 e.EntryType == LedgerEntryType.Release).ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_ReleaseFailureKeepsThePaymentUnknownAndFundsHeld()
    {
        await using var harness = await CreateHarnessAsync(
            billerResult: new BillPaymentResult(false, "ELC-declined", "Payment declined."),
            failRelease: true);

        var result = await harness.Service.ProcessAsync(
            harness.UserId,
            "release-failure-key",
            CreateRequest());

        Assert.Equal(PaymentStatus.Unknown, result.Payment.Status);
        var balance = await harness.Wallet.GetBalanceAsync(harness.UserId);
        Assert.Equal(48m, balance.Available);
        Assert.Equal(52m, balance.Held);
        Assert.Empty(await harness.Db.LedgerEntries.Where(
            e => e.EntryType == LedgerEntryType.Capture ||
                 e.EntryType == LedgerEntryType.Release).ToListAsync());
    }

    [Fact]
    public void Payment_RejectsAnInvalidStateTransition()
    {
        var payment = new Payment(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "state-key",
            "request-hash",
            10m,
            0m);

        Assert.False(PaymentStateMachine.CanTransition(
            PaymentStatus.Initiated,
            PaymentStatus.Completed));
        Assert.False(PaymentStateMachine.CanTransition(
            PaymentStatus.Failed,
            PaymentStatus.Refunded));
        Assert.Equal(8, (int)PaymentStatus.Refunded);
        Assert.Throws<InvalidOperationException>(() =>
            payment.ChangeStatus(PaymentStatus.Completed));

        payment.ChangeStatus(PaymentStatus.FundsHeld);
        payment.ChangeStatus(PaymentStatus.SentToBiller);
        payment.ChangeStatus(PaymentStatus.Completed);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    [Fact]
    public async Task PaymentsController_GetReturns404ForMissingPayment()
    {
        await using var harness = await CreateHarnessAsync();
        var controller = CreateController(harness.Service, harness.UserId, harness.Db);

        var result = await controller.GetById(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task PaymentsController_CreateReturns201ForACompletedPayment()
    {
        await using var harness = await CreateHarnessAsync();
        var controller = CreateController(harness.Service, harness.UserId, harness.Db);
        controller.Request.Headers["Idempotency-Key"] = "controller-key";

        var result = await controller.Create(CreateRequest(), CancellationToken.None);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.IsType<PaymentResponse>(created.Value);
    }

    [SqlServerFact]
    public async Task ProcessAsync_ConcurrentIdenticalRequestsCreateOnePaymentOnSqlServer()
    {
        var connectionString = Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")!;

        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"PayLinkPaymentTest_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        try
        {
            Guid userId;
            Guid serviceId;
            await using (var setupDb = new AppDbContext(options))
            {
                await setupDb.Database.MigrateAsync();

                // The migration already seeds the billers and their services (BillerConfiguration
                // and BillerServiceConfiguration HasData), electroco/Electricity included. Adding
                // a second "electroco" biller is refused by the unique index IX_Billers_Code, and
                // its BillerService row then fails FK_BillerServices_Billers_BillerId, so the test
                // reuses the seeded service instead of inserting its own.
                var electroCo = await setupDb.Billers.SingleAsync(b => b.Code == BillerCodes.ElectroCo);
                serviceId = await setupDb.BillerServices
                    .Where(s => s.BillerId == electroCo.Id && s.Name == "Electricity")
                    .Select(s => s.Id)
                    .SingleAsync();

                var user = new User("Concurrent payment customer");
                setupDb.Users.Add(user);
                await setupDb.SaveChangesAsync();

                var users = new UserService(setupDb);
                var wallet = new WalletService(setupDb, users);
                await wallet.TopUpAsync(user.Id, 100m);
                userId = user.Id;
            }

            var gateway = new FakeGateway(null, null);
            var feeCalculator = new ConcurrentFeeCalculator();
            PaymentProcessingResult firstResult;
            PaymentProcessingResult secondResult;
            await using (var firstDb = new AppDbContext(options))
            await using (var secondDb = new AppDbContext(options))
            {
                var firstService = CreateSqlPaymentService(firstDb, gateway, feeCalculator);
                var secondService = CreateSqlPaymentService(secondDb, gateway, feeCalculator);
                var request = new PaymentRequest(serviceId, "account-123", 50m);

                var results = await Task.WhenAll(
                    firstService.ProcessAsync(userId, "sql-concurrent-key", request),
                    secondService.ProcessAsync(userId, "sql-concurrent-key", request));
                firstResult = results[0];
                secondResult = results[1];

                firstDb.ChangeTracker.Clear();
                Assert.Single(await firstDb.Payments.ToListAsync());
                Assert.Single(await firstDb.LedgerEntries.Where(
                    e => e.EntryType == LedgerEntryType.Hold).ToListAsync());
                Assert.Single(await firstDb.LedgerEntries.Where(
                    e => e.EntryType == LedgerEntryType.Capture).ToListAsync());
            }

            Assert.Equal(firstResult.Payment.Id, secondResult.Payment.Id);
            Assert.Equal(1, gateway.PayCount);
        }
        finally
        {
            await using var cleanupDb = new AppDbContext(options);
            await cleanupDb.Database.EnsureDeletedAsync();
        }
    }

    private static PaymentRequest CreateRequest(decimal amount = 50m)
        => new(BillerServiceId, "account-123", amount);

    private static PaymentsController CreateController(IPaymentService service, Guid userId, AppDbContext db)
    {
        var controller = new PaymentsController(service, new UserService(db), new TestWebHostEnvironment());
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-Id"] = userId.ToString();
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return controller;
    }

    private static PaymentService CreateSqlPaymentService(
        AppDbContext db,
        FakeGateway gateway,
        IFeeCalculator fees)
    {
        var users = new UserService(db);
        var ledger = new WalletService(db, users);
        return new PaymentService(
            db,
            users,
            ledger,
            new BillerCatalogRepository(db),
            new FakeGatewayFactory(gateway),
            fees,
            new FakeFraudChecker(new FraudResult(true)),
            CreateCommissionService(db, ledger),
            new UnitOfWork(db),
            NullLogger<PaymentService>.Instance);
    }

    private static ICommissionService CreateCommissionService(AppDbContext db, IWalletLedger wallet)
        => new CommissionService(
            db,
            wallet,
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Fees:CommissionRate"] = "0.40"
                })
                .Build());

    private static async Task<Harness> CreateHarnessAsync(
        decimal initialBalance = 100m,
        bool serviceExists = true,
        FraudResult? fraudResult = null,
        BillPaymentResult? billerResult = null,
        Exception? billerException = null,
        bool failCapture = false,
        bool failRelease = false)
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
        if (initialBalance > 0)
            await wallet.TopUpAsync(user.Id, initialBalance);

        var gateway = new FakeGateway(billerResult, billerException);
        var ledger = failCapture || failRelease
            ? new FailingWalletLedger(wallet, failCapture, failRelease)
            : (IWalletLedger)wallet;
        var service = new PaymentService(
            db,
            users,
            ledger,
            new FakeBillerCatalog(serviceExists),
            new FakeGatewayFactory(gateway),
            new FakeFeeCalculator(2m),
            new FakeFraudChecker(fraudResult ?? new FraudResult(true)),
            CreateCommissionService(db, ledger),
            new UnitOfWork(db),
            NullLogger<PaymentService>.Instance);

        return new Harness(db, user.Id, wallet, gateway, service);
    }

    private sealed class Harness(
        AppDbContext db,
        Guid userId,
        WalletService wallet,
        FakeGateway gateway,
        PaymentService service) : IAsyncDisposable
    {
        public AppDbContext Db { get; } = db;
        public Guid UserId { get; } = userId;
        public WalletService Wallet { get; } = wallet;
        public FakeGateway Gateway { get; } = gateway;
        public PaymentService Service { get; } = service;

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private sealed class FakeBillerCatalog(bool serviceExists) : IBillerCatalog
    {
        public Task<IReadOnlyList<BillerServiceInfo>> ListServicesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<BillerServiceInfo>>(Array.Empty<BillerServiceInfo>());

        public Task<BillerServiceInfo?> FindServiceByBillerCodeAsync(
            string billerCode,
            CancellationToken ct = default)
            => Task.FromResult<BillerServiceInfo?>(null);

        public Task<Guid?> FindBillerIdOfServiceAsync(Guid billerServiceId, CancellationToken ct = default)
            => Task.FromResult<Guid?>(null);

        public Task<BillerServiceInfo?> FindServiceAsync(Guid billerServiceId, CancellationToken ct = default)
            => Task.FromResult<BillerServiceInfo?>(
                serviceExists && billerServiceId == BillerServiceId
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

    private sealed class FakeGateway(
        BillPaymentResult? result,
        Exception? exception) : IBillerGateway
    {
        private int _payCount;

        public string BillerId => "electroco";
        public int PayCount => Volatile.Read(ref _payCount);

        public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
            => Task.FromResult(new BillInquiry(BillerId, accountNumber, 50m, null, false));

        public Task<BillPaymentResult> PayAsync(
            string accountNumber,
            decimal amount,
            string reference,
            CancellationToken ct = default)
        {
            Interlocked.Increment(ref _payCount);
            if (exception is not null)
                throw exception;

            return Task.FromResult(result ?? new BillPaymentResult(true, "ELC-payment", null));
        }
    }

    private sealed class FakeFeeCalculator(decimal fee) : IFeeCalculator
    {
        public Task<decimal> CalculateAsync(
            Guid billerServiceId,
            decimal amount,
            CancellationToken cancellationToken = default)
            => Task.FromResult(fee);
    }

    private sealed class ConcurrentFeeCalculator : IFeeCalculator
    {
        private readonly TaskCompletionSource<bool> _bothRequests =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        public async Task<decimal> CalculateAsync(
            Guid billerServiceId,
            decimal amount,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 2)
                _bothRequests.TrySetResult(true);

            await _bothRequests.Task.WaitAsync(cancellationToken);
            return 2m;
        }
    }

    private sealed class FakeFraudChecker(FraudResult result) : IFraudChecker
    {
        public Task<FraudResult> CheckAsync(Guid userId, decimal amount, CancellationToken ct = default)
            => Task.FromResult(result);
    }

    private sealed class FailingWalletLedger(
        IWalletLedger inner,
        bool failCapture,
        bool failRelease) : IWalletLedger
    {
        public Task<WalletBalanceDto> GetBalanceAsync(Guid userId, CancellationToken ct = default)
            => inner.GetBalanceAsync(userId, ct);

        public Task<LedgerMovement> HoldAsync(
            Guid userId,
            decimal amount,
            Guid paymentId,
            string? reference = null,
            CancellationToken ct = default)
            => inner.HoldAsync(userId, amount, paymentId, reference, ct);

        public Task<LedgerMovement> ReleaseAsync(
            Guid userId,
            decimal amount,
            Guid paymentId,
            string? reference = null,
            CancellationToken ct = default)
            => failRelease
                ? throw new InvalidOperationException("Simulated release failure.")
                : inner.ReleaseAsync(userId, amount, paymentId, reference, ct);

        public Task<LedgerMovement> CaptureAsync(
            Guid userId,
            decimal amount,
            Guid paymentId,
            string? reference = null,
            CancellationToken ct = default)
            => failCapture
                ? throw new InvalidOperationException("Simulated capture failure.")
                : inner.CaptureAsync(userId, amount, paymentId, reference, ct);

        public Task<LedgerMovement> RefundAsync(
            Guid userId,
            decimal amount,
            Guid paymentId,
            string? reference = null,
            CancellationToken ct = default)
            => inner.RefundAsync(userId, amount, paymentId, reference, ct);

        public Task<LedgerMovement> CreditCommissionAsync(
            Guid userId,
            decimal amount,
            Guid paymentId,
            CancellationToken ct = default)
            => inner.CreditCommissionAsync(userId, amount, paymentId, ct);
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

    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")))
                Skip = "PAYLINK_TEST_CONNECTION is not configured.";
        }
    }
}
