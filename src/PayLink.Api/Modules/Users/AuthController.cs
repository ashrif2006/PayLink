using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Modules.Users;

public sealed record RegisterRequest(string Name);

public sealed record RegistrationResponse(
    Guid UserId,
    string Name,
    UserRole Role,
    VerificationLevel VerificationLevel,
    decimal DailyLimit);

/// <summary>
/// US-01: customer registration. Login and JWT are still deferred, so this is the only auth endpoint.
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly UserService _users;
    private readonly WalletService _wallets;
    private readonly IConfiguration _configuration;

    public AuthController(UserService users, WalletService wallets, IConfiguration configuration)
    {
        _users = users;
        _wallets = wallets;
        _configuration = configuration;
    }

    [HttpPost("register")]
    [ProducesResponseType(typeof(RegistrationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RegistrationResponse>> Register(
        RegisterRequest request,
        CancellationToken ct)
    {
        try
        {
            var user = await _users.RegisterAsync(request.Name, ct);

            // US-01: the new customer gets an empty wallet straight away.
            await _wallets.GetOrCreateAsync(user.Id, ct);

            // US-01: BASIC customers get the 5,000 EGP daily limit; it comes from this setting.
            var dailyLimit = _configuration.GetValue<decimal>("Fraud:BasicDailyLimit");

            // There is no GET /api/users/{id} resource yet, so there is no Location to point at.
            return Created((string?)null, new RegistrationResponse(
                user.Id,
                user.Name,
                user.Role,
                user.VerificationLevel,
                dailyLimit));
        }
        catch (DuplicateUserException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
