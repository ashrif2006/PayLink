// Covers: US-21 account management - an administrator blocks and unblocks a customer, anyone else
// is refused, and the block is what the fraud checks and payments read.
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using PayLink.Api.Data;
using PayLink.Api.Modules.Users;
using Xunit;

namespace PayLink.Tests.Users;

public class BlockUserTests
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

    private sealed record Seeded(AppDbContext Db, User Admin, User Customer);

    private static async Task<Seeded> SeedAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var db = new AppDbContext(options);

        var admin = new User("Support Admin", UserRole.Admin);
        var customer = new User("Mona Adel", UserRole.Customer);
        db.Users.AddRange(admin, customer);
        await db.SaveChangesAsync();

        return new Seeded(db, admin, customer);
    }

    private static UsersController CreateController(
        AppDbContext db,
        Guid? callerId,
        string environmentName = "Development")
    {
        var httpContext = new DefaultHttpContext();
        if (callerId is not null)
            httpContext.Request.Headers["X-User-Id"] = callerId.Value.ToString();

        return new UsersController(
            new UserService(db),
            new FakeWebHostEnvironment { EnvironmentName = environmentName })
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    [Fact] // US-21: an administrator blocks an account
    public async Task Admin_blocks_a_customer_account()
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;
        var controller = CreateController(db, seeded.Admin.Id);

        var response = await controller.Block(seeded.Customer.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(response);
        Assert.True((await db.Users.SingleAsync(u => u.Id == seeded.Customer.Id)).IsBlocked);
    }

    [Fact] // US-21: unblocking clears both the flag and any expiry
    public async Task Admin_unblocks_a_customer_account()
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;
        var users = new UserService(db);
        await users.BlockAsync(seeded.Customer.Id, DateTime.UtcNow.AddMinutes(10));

        var controller = CreateController(db, seeded.Admin.Id);
        var response = await controller.Unblock(seeded.Customer.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(response);
        var customer = await db.Users.SingleAsync(u => u.Id == seeded.Customer.Id);
        Assert.False(customer.IsBlocked);
        Assert.Null(customer.BlockedUntil);
    }

    [Theory] // US-21: blocking is an administrator action only
    [InlineData("customer")]
    [InlineData("unknown")]
    public async Task Block_is_refused_for_a_caller_that_is_not_an_admin(string caller)
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;
        var callerId = caller == "customer" ? seeded.Customer.Id : Guid.NewGuid();
        var controller = CreateController(db, callerId);

        var response = await controller.Block(seeded.Customer.Id, CancellationToken.None);

        if (caller == "customer")
        {
            var forbidden = Assert.IsType<ObjectResult>(response);
            Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
        }
        else
        {
            Assert.IsType<UnauthorizedResult>(response);
        }

        Assert.False((await db.Users.SingleAsync(u => u.Id == seeded.Customer.Id)).IsBlocked);
    }

    [Fact] // Unblocking is an administrator action too
    public async Task Unblock_is_forbidden_for_a_customer_caller()
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;
        var controller = CreateController(db, seeded.Customer.Id);

        var response = await controller.Unblock(seeded.Customer.Id, CancellationToken.None);

        var forbidden = Assert.IsType<ObjectResult>(response);
        Assert.Equal(StatusCodes.Status403Forbidden, forbidden.StatusCode);
    }

    [Fact] // No caller at all is 401, and so is an id the directory does not know
    public async Task Block_without_a_known_caller_is_unauthorized()
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;

        var noCaller = CreateController(db, callerId: null);
        var unknownCaller = CreateController(db, Guid.NewGuid());

        Assert.IsType<UnauthorizedResult>(await noCaller.Block(seeded.Customer.Id, CancellationToken.None));
        Assert.IsType<UnauthorizedResult>(await unknownCaller.Block(seeded.Customer.Id, CancellationToken.None));
    }

    [Fact] // The header is ignored outside Development, as in the other controllers
    public async Task Block_is_unauthorized_outside_development()
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;
        var controller = CreateController(db, seeded.Admin.Id, "Production");

        var response = await controller.Block(seeded.Customer.Id, CancellationToken.None);

        Assert.IsType<UnauthorizedResult>(response);
    }

    [Fact] // Blocking a user that does not exist is 404, not a 500
    public async Task Block_returns_not_found_for_an_unknown_account()
    {
        var seeded = await SeedAsync();
        await using var db = seeded.Db;
        var controller = CreateController(db, seeded.Admin.Id);

        var response = await controller.Block(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(response);
    }
}
