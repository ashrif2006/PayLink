using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Common;

/// <summary>
/// Who is calling an operator endpoint. Same dev-only X-User-Id rule as the customer endpoints
/// (TODO: replace with the caller from the authentication token), plus the role check the
/// administrator, support and operations use cases need.
/// </summary>
public static class OperatorGate
{
    public static bool TryGetCallerId(
        HttpRequest request,
        IWebHostEnvironment environment,
        out Guid userId)
    {
        userId = Guid.Empty;
        if (!environment.IsDevelopment())
            return false;

        return Guid.TryParse(request.Headers["X-User-Id"].FirstOrDefault(), out userId);
    }

    /// <summary>Returns the caller id, and the response to send when the caller may not proceed.</summary>
    public static async Task<(Guid UserId, IActionResult? Rejection)> RequireRoleAsync(
        HttpRequest request,
        IWebHostEnvironment environment,
        IUserDirectory users,
        string allowedDescription,
        CancellationToken ct,
        params UserRole[] roles)
    {
        if (!TryGetCallerId(request, environment, out var userId))
            return (Guid.Empty, new UnauthorizedResult());

        var caller = await users.GetAsync(userId, ct);
        if (caller is null)
            return (Guid.Empty, new UnauthorizedResult());

        if (!roles.Contains(caller.Role))
        {
            // A plain 403, not Forbid(): the app has no authentication scheme yet, so Forbid() throws.
            return (userId, new ObjectResult(
                new { error = $"Only {allowedDescription} can use this endpoint." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            });
        }

        return (userId, null);
    }
}
