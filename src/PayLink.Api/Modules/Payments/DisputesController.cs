using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Common;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Payments;

/// <summary>UC-17: support opens, lists and resolves payment disputes.</summary>
[ApiController]
[Route("api/disputes")]
public sealed class DisputesController : ControllerBase
{
    private readonly IDisputeService _disputes;
    private readonly IUserDirectory _users;
    private readonly IWebHostEnvironment _environment;

    public DisputesController(
        IDisputeService disputes,
        IUserDirectory users,
        IWebHostEnvironment environment)
    {
        _disputes = disputes;
        _users = users;
        _environment = environment;
    }

    [HttpPost]
    [ProducesResponseType(typeof(DisputeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Open([FromBody] OpenDisputeRequest request, CancellationToken ct)
    {
        var (callerId, rejection) = await RequireSupportAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            var dispute = await _disputes.OpenAsync(
                request.PaymentId,
                callerId,
                request.Reason,
                ct);

            return StatusCode(StatusCodes.Status201Created, dispute);
        }
        catch (PaymentNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DisputeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] DisputeStatus? status, CancellationToken ct)
    {
        var (_, rejection) = await RequireSupportAsync(ct);
        if (rejection is not null)
            return rejection;

        return Ok(await _disputes.ListAsync(status, ct));
    }

    [HttpPost("{id:guid}/resolve")]
    [ProducesResponseType(typeof(DisputeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Resolve(
        Guid id,
        [FromBody] ResolveDisputeRequest request,
        CancellationToken ct)
    {
        var (_, rejection) = await RequireSupportAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            return Ok(await _disputes.ResolveAsync(
                id,
                request.Upheld,
                request.Resolution,
                request.Refund,
                ct));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (DisputeAlreadyResolvedException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (PaymentNotRefundableException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private Task<(Guid UserId, IActionResult? Rejection)> RequireSupportAsync(CancellationToken ct)
        => OperatorGate.RequireRoleAsync(
            Request,
            _environment,
            _users,
            "support or an administrator",
            ct,
            UserRole.Support,
            UserRole.Admin);
}
