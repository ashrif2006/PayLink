using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Common;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fees;

/// <summary>US-16 / UC-13: administrators manage the fee rules and the promotions.</summary>
[ApiController]
[Route("api/admin/fees")]
public sealed class AdminFeesController : ControllerBase
{
    private readonly IFeeAdministration _fees;
    private readonly IUserDirectory _users;
    private readonly IWebHostEnvironment _environment;

    public AdminFeesController(
        IFeeAdministration fees,
        IUserDirectory users,
        IWebHostEnvironment environment)
    {
        _fees = fees;
        _users = users;
        _environment = environment;
    }

    [HttpGet("rules")]
    [ProducesResponseType(typeof(IReadOnlyList<FeeRuleEntry>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListRules(CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        return Ok(await _fees.ListRulesAsync(ct));
    }

    [HttpPut("rules/{billerServiceId:guid}")]
    [ProducesResponseType(typeof(FeeRuleEntry), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetRule(
        Guid billerServiceId,
        [FromBody] SetFeeRuleRequest request,
        CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            return Ok(await _fees.SetRuleAsync(billerServiceId, request, ct));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("promotions")]
    [ProducesResponseType(typeof(IReadOnlyList<PromotionEntry>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListPromotions(CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        return Ok(await _fees.ListPromotionsAsync(ct));
    }

    [HttpPost("promotions")]
    [ProducesResponseType(typeof(PromotionEntry), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreatePromotion(
        [FromBody] CreatePromotionRequest request,
        CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            var promotion = await _fees.CreatePromotionAsync(request, ct);
            return StatusCode(StatusCodes.Status201Created, promotion);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("promotions/{promotionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePromotion(Guid promotionId, CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            await _fees.DeletePromotionAsync(promotionId, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    private Task<(Guid UserId, IActionResult? Rejection)> RequireAdminAsync(CancellationToken ct)
        => OperatorGate.RequireRoleAsync(
            Request,
            _environment,
            _users,
            "an administrator",
            ct,
            UserRole.Admin);
}
