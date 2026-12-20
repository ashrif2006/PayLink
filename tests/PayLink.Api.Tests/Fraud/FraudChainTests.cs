using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PayLink.Api.Data;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Tests.Fraud;

/// <summary>
/// The fraud rules are a real chain: each link runs in order and a rejection ends it.
/// </summary>
public sealed class FraudChainTests
{
    [Fact]
    public async Task RulesRunInOrderUntilTheFirstRejection()
    {
        var calls = new List<string>();
        var first = new RecordingRule("first", calls, allowed: true);
        var second = new RecordingRule("second", calls, allowed: false);
        var third = new RecordingRule("third", calls, allowed: true);

        first.SetNext(second).SetNext(third);

        var result = await first.HandleAsync(new FraudContext(new User("Test customer"), 100m));

        Assert.False(result.IsAllowed);
        Assert.Equal("second refused", result.Reason);
        Assert.Equal(new[] { "first", "second" }, calls);
    }

    [Fact]
    public async Task AnAllowedPaymentRunsEveryRule()
    {
        var calls = new List<string>();
        var first = new RecordingRule("first", calls, allowed: true);
        var second = new RecordingRule("second", calls, allowed: true);

        first.SetNext(second);

        var result = await first.HandleAsync(new FraudContext(new User("Test customer"), 100m));

        Assert.True(result.IsAllowed);
        Assert.Equal(new[] { "first", "second" }, calls);
    }

    [Fact]
    public void SetNextReturnsTheNextLinkSoTheChainCanBeBuiltInOneExpression()
    {
        var calls = new List<string>();
        var first = new RecordingRule("first", calls, allowed: true);
        var second = new RecordingRule("second", calls, allowed: true);
        var third = new RecordingRule("third", calls, allowed: true);

        var tail = first.SetNext(second).SetNext(third);

        Assert.Same(second, first.Next);
        Assert.Same(third, second.Next);
        Assert.Same(third, tail);
        Assert.Null(third.Next);
    }

    [Fact]
    public void BuildLinksTheHandlersInTheOrderTheyAreGiven()
    {
        var calls = new List<string>();
        var handlers = new IFraudCheckHandler[]
        {
            new RecordingRule("first", calls, allowed: true),
            new RecordingRule("second", calls, allowed: true),
            new RecordingRule("third", calls, allowed: true)
        };

        var head = FraudChain.Build(handlers);

        Assert.Same(handlers[0], head);
        Assert.Same(handlers[1], ((FraudRuleBase)handlers[0]).Next);
        Assert.Same(handlers[2], ((FraudRuleBase)handlers[1]).Next);
        Assert.Null(((FraudRuleBase)handlers[2]).Next);
    }

    [Fact]
    public async Task TheRealChainChecksABlockedAccountBeforeTheDailyLimit()
    {
        // The registration order is BlockedAccount -> DailyLimit -> Velocity. A blocked account must
        // be refused by the first rule, so the reason is the block, not the amount.
        var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        await using var _ = db;

        var user = new User("Blocked customer");
        user.Block();
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Fraud:BasicDailyLimit"] = "100",
                ["Fraud:VerifiedDailyLimit"] = "100",
                ["Fraud:MaxPayments"] = "5",
                ["Fraud:WindowSeconds"] = "60",
                ["Fraud:BlockMinutes"] = "10"
            })
            .Build();

        var checker = new FraudChecker(
            db,
            new IFraudCheckHandler[]
            {
                new BlockedAccountCheck(),
                new DailyLimitCheck(new PaymentHistoryRepository(db), configuration),
                new VelocityCheck(new PaymentHistoryRepository(db), configuration)
            });

        var result = await checker.CheckAsync(user.Id, 6000m);

        Assert.False(result.IsAllowed);
        Assert.Equal("Account is blocked.", result.Reason);
    }

    private sealed class RecordingRule(
        string name,
        List<string> calls,
        bool allowed) : FraudRuleBase
    {
        protected override Task<FraudResult> CheckAsync(FraudContext context, CancellationToken ct)
        {
            calls.Add(name);
            return Task.FromResult(allowed
                ? new FraudResult(true)
                : new FraudResult(false, $"{name} refused"));
        }
    }
}
