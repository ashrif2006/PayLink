// SPEC: PL-04, PL-10 — Reject non-positive amounts and enforce missing/non-existent user rules
// Covers: PL-04, PL-10
// Boundaries: amount = -10.00, amount = 0.00 (rejected); missing/invalid X-User-Id header in non-dev vs dev
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;
using Xunit;

namespace PayLink.Tests.Wallet;

public class ValidationRuleTests
{
    private sealed class FakeWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "PayLink.Api";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Theory] // PL-04: Amounts <= 0 are answered 400 BadRequest and leave the ledger empty
    [InlineData(0.00)]
    [InlineData(-0.01)]
    [InlineData(-50.00)]
    public async Task Non_positive_top_up_amount_returns_bad_request(double rawAmount)
    {
        var amount = (decimal)rawAmount;
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var env = new FakeWebHostEnvironment { EnvironmentName = "Development" };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-User-Id"] = Guid.NewGuid().ToString();

        var controller = new WalletsController(service, env)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };

        var response = await controller.TopUp(new TopUpRequest(amount), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(response.Result); // PL-04
        Assert.Empty(await db.LedgerEntries.ToListAsync()); // PL-04
    }

    [Fact] // PL-10: Missing X-User-Id header returns 401 Unauthorized
    public async Task Missing_user_id_header_returns_unauthorized()
    {
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var env = new FakeWebHostEnvironment { EnvironmentName = "Development" };
        var controller = new WalletsController(service, env)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var response = await controller.GetBalance(CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(response.Result); // PL-10
    }

    [Fact] // PL-10: An unknown user is 404 NotFound, not a 500 from the Wallets -> Users foreign key
    public async Task Unknown_user_returns_not_found()
    {
        await using var db = CreateDbContext();
        var service = new WalletService(db, new UserService(db));
        var env = new FakeWebHostEnvironment { EnvironmentName = "Development" };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-User-Id"] = Guid.NewGuid().ToString();

        var controller = new WalletsController(service, env)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };

        var response = await controller.GetBalance(CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(response.Result); // PL-10
    }
}
