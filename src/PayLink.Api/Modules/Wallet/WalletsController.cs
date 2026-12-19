using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Wallet;

[ApiController]
[Route("wallets/me")]
public class WalletsController : ControllerBase
{
    private readonly WalletService _walletService;
    private readonly IWebHostEnvironment _env;

    public WalletsController(WalletService walletService, IWebHostEnvironment env)
    {
        _walletService = walletService;
        _env = env;
    }

    // TODO: dev-only لحد ما الـ auth يتقرر. بعد كده الـ user يجي من الـ token.
    private bool TryGetUserId(out Guid userId)
    {
        userId = Guid.Empty;
        if (!_env.IsDevelopment()) return false;
        return Guid.TryParse(Request.Headers["X-User-Id"].FirstOrDefault(), out userId);
    }

    [HttpGet]
    public async Task<ActionResult<WalletBalanceDto>> GetBalance(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        return await RunAsync(() => _walletService.GetBalanceAsync(userId, ct));
    }

    [HttpGet("ledger")]
    public async Task<ActionResult<IReadOnlyList<LedgerEntryDto>>> GetLedger(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        return await RunAsync(() => _walletService.GetLedgerAsync(userId, ct));
    }

    [HttpPost("top-up")]
    public async Task<ActionResult<WalletBalanceDto>> TopUp(TopUpRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        return await RunAsync(() => _walletService.TopUpAsync(userId, request.Amount, ct));
    }

    // PL-10: an unknown user is 404, not a 500 from the Wallets -> Users foreign key.
    // PL-04: a non-positive amount is rejected by WalletService with ArgumentException.
    // That is the caller's mistake, so it answers 400 instead of the default 500.
    private async Task<ActionResult<T>> RunAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
