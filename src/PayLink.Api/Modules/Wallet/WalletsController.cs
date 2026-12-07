using Microsoft.AspNetCore.Mvc;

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
        return Ok(await _walletService.GetBalanceAsync(userId, ct));
    }

    [HttpGet("ledger")]
    public async Task<ActionResult<IReadOnlyList<LedgerEntryDto>>> GetLedger(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        return Ok(await _walletService.GetLedgerAsync(userId, ct));
    }

    [HttpPost("top-up")]
    public async Task<ActionResult<WalletBalanceDto>> TopUp(TopUpRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        return Ok(await _walletService.TopUpAsync(userId, request.Amount, ct));
    }
}