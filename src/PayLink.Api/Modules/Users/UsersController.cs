using Microsoft.AspNetCore.Mvc;

namespace PayLink.Api.Modules.Users;

/// <summary>US-21: support staff block and unblock a customer account. Administrators only.</summary>
[ApiController]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly IUserDirectory _users;
    private readonly IWebHostEnvironment _environment;

    public UsersController(IUserDirectory users, IWebHostEnvironment environment)
    {
        _users = users;
        _environment = environment;
    }

    [HttpPost("{id:guid}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Block(Guid id, CancellationToken ct)
    {
        if (await RejectNonAdminAsync(ct) is { } rejected)
            return rejected;

        try
        {
            await _users.BlockAsync(id, null, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [HttpPost("{id:guid}/unblock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken ct)
    {
        if (await RejectNonAdminAsync(ct) is { } rejected)
            return rejected;

        try
        {
            await _users.UnblockAsync(id, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    /// <summary>Returns the response to send when the caller is not an administrator, or null when it is.</summary>
    private async Task<IActionResult?> RejectNonAdminAsync(CancellationToken ct)
    {
        if (!TryGetUserId(out var callerId))
            return Unauthorized();

        var caller = await _users.GetAsync(callerId, ct);
        if (caller is null)
            return Unauthorized();

        // A plain 403, not Forbid(): the app has no authentication scheme yet, so Forbid() would throw.
        if (caller.Role != UserRole.Admin)
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { error = "Only an administrator can block or unblock an account." });

        return null;
    }

    // TODO: dev-only, same as WalletsController and PaymentsController, until the caller comes from a token.
    private bool TryGetUserId(out Guid userId)
    {
        userId = Guid.Empty;
        if (!_environment.IsDevelopment()) return false;
        return Guid.TryParse(Request.Headers["X-User-Id"].FirstOrDefault(), out userId);
    }
}
