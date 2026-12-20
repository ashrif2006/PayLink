using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PayLink.Api.Common;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Tests.Fees;

/// <summary>
/// US-17 / UC-11 at the payment-flow level: a payment an agent makes for a customer must credit the
/// agent its share of the fee, inside the settlement, exactly once.
/// </summary>
public sealed class CommissionInPaymentFlowTests
{
    private static readonly Guid BillerServiceId = Guid.NewGuid();
    private const decimal Fee = 2m;
    private const decimal ExpectedCommission = 0.8m; // 40% of the 2.00 service fee

    [Fact]
    public async Task CompletedPaymentWithAgentWritesOneCommissionEntryAndCreditsTheAgentWallet()
    {
        await using var harness = await Harness.CreateAsync();

        var result = await harness.Service.ProcessAsync(
            harness.CustomerId,
            "agent-payment-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m, harness.AgentId));

        Assert.Equal(PaymentStatus.Completed, result.Payment.Status);

        var entry = await harness.Db.CommissionEntries.SingleAsync();
        Assert.Equal(result.Payment.Id, entry.PaymentId);
        Assert.Equal(harness.AgentId, entry.AgentId);
        Assert.Equal(ExpectedCommission, entry.CommissionAmount);
        Assert.Equal(CommissionStatus.Credited, entry.Status);

        var agentBalance = await harness.Wallet.GetBalanceAsync(harness.AgentId);
        Assert.Equal(ExpectedCommission, agentBalance.Available);
        Assert.Equal(0m, agentBalance.Held);

        var commissionEntries = await harness.Db.LedgerEntries
            .Where(e => e.PaymentId == result.Payment.Id && e.EntryType == LedgerEntryType.Commission)
            .ToListAsync();
        Assert.Single(commissionEntries);
        Assert.Equal(ExpectedCommission, commissionEntries[0].Amount);
    }

    [Fact]
    public async Task ReplayingTheSamePaymentDoesNotCreditTheCommissionTwice()
    {
        await using var harness = await Harness.CreateAsync();
        var request = new PaymentRequest(BillerServiceId, "account-123", 50m, harness.AgentId);

        var first = await harness.Service.ProcessAsync(harness.CustomerId, "agent-replay-key", request);
        var replay = await harness.Service.ProcessAsync(harness.CustomerId, "agent-replay-key", request);

        Assert.False(first.IsReplay);
        Assert.True(replay.IsReplay);
        Assert.Equal(first.Payment.Id, replay.Payment.Id);

        Assert.Equal(1, await harness.Db.CommissionEntries.CountAsync());

        var agentBalance = await harness.Wallet.GetBalanceAsync(harness.AgentId);
        Assert.Equal(ExpectedCommission, agentBalance.Available);
    }

    [Fact]
    public async Task CompletedPaymentWithoutAnAgentCreditsNoCommission()
    {
        await using var harness = await Harness.CreateAsync();

        var result = await harness.Service.ProcessAsync(
            harness.CustomerId,
            "no-agent-key",
            new PaymentRequest(BillerServiceId, "account-123", 50m));

        Assert.Equal(PaymentStatus.Completed, result.Payment.Status);
        Assert.Empty(await harness.Db.CommissionEntries.ToListAsync());
        Assert.Empty(await harness.Db.LedgerEntries
            .Where(e => e.EntryType == LedgerEntryType.Commission)
            .ToListAsync());
    }

    private sealed class Harness(
        AppDbContext db,
        Guid customerId,
        Guid agentId,
        WalletService wallet,
        PaymentService service) : IAsyncDisposable
    {
        public AppDbContext Db { get; } = db;
        public Guid CustomerId { get; } = customerId;
        public Guid AgentId { get; } = agentId;
        public WalletService Wallet { get; } = wallet;
        public PaymentService Service { get; } = service;

        public ValueTask DisposeAsync() => Db.DisposeAsync();

        public static async Task<Harness> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            var db = new AppDbContext(options);

            var customer = new User("Test customer");
            var agent = new User("Test agent", UserRole.Agent);
            db.Users.AddRange(customer, agent);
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

            var service = new PaymentService(
                db,
                users,
                wallet,
                new FakeBillerCatalog(),
                new FakeGatewayFactory(new FakeGateway()),
                new FakeFeeCalculator(Fee),
                new FakeFraudChecker(new FraudResult(true)),
                new CommissionService(db, wallet, configuration),
                new UnitOfWork(db),
                NullLogger<PaymentService>.Instance);

            return new Harness(db, customer.Id, agent.Id, wallet, service);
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
}
