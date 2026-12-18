using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Users;
using Xunit;

namespace PayLink.Api.Tests.Fraud;

public class BlockedAccountCheckTests
{
    [Fact]
    public async Task RejectsPermanentlyBlockedAccount()
    {
        var user = new User("Test Customer");
        user.Block();

        var handler = new BlockedAccountCheck();

        var result = await handler.CheckAsync(user, 100m);

        Assert.False(result.IsAllowed);
        Assert.Equal("Account is blocked.", result.Reason);
    }

    [Fact]
    public async Task RejectsTemporarilyBlockedAccount()
    {
        var user = new User("Test Customer");
        user.Block(DateTime.UtcNow.AddMinutes(10));

        var handler = new BlockedAccountCheck();

        var result = await handler.CheckAsync(user, 100m);

        Assert.False(result.IsAllowed);
        Assert.True(user.IsBlocked);
    }

    [Fact]
    public async Task AllowsAccountAfterBlockExpires()
    {
        var user = new User("Test Customer");
        user.Block(DateTime.UtcNow.AddMinutes(-1));

        var handler = new BlockedAccountCheck();

        var result = await handler.CheckAsync(user, 100m);

        Assert.True(result.IsAllowed);
        Assert.False(user.IsBlocked);
        Assert.Null(user.BlockedUntil);
    }
}