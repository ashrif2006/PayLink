using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Common;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Reconciliation;

/// <summary>US-25 / UC-16: operations users generate and review daily reconciliation reports.</summary>
[ApiController]
[Route("api/reconciliation")]
public sealed class ReconciliationController : ControllerBase
{
    private readonly IReconciliationService _reconciliation;
    private readonly IUserDirectory _users;
    private readonly IWebHostEnvironment _environment;

    public ReconciliationController(
        IReconciliationService reconciliation,
        IUserDirectory users,
        IWebHostEnvironment environment)
    {
        _reconciliation = reconciliation;
        _users = users;
        _environment = environment;
    }

    [HttpPost("reports")]
    [ProducesResponseType(typeof(ReconciliationReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Generate([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var (_, rejection) = await RequireOperationsAsync(ct);
        if (rejection is not null)
            return rejection;

        return Ok(await _reconciliation.GenerateAsync(date, ct));
    }

    /// <summary>US-25: compares a biller settlement file with PayLink's own records.</summary>
    [HttpPost("settlement")]
    [ProducesResponseType(typeof(ReconciliationReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ReconcileSettlement(
        [FromBody] SettlementFileRequest request,
        CancellationToken ct)
    {
        var (_, rejection) = await RequireOperationsAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            return Ok(await _reconciliation.ReconcileWithSettlementFileAsync(
                request.BillerId,
                request.Date,
                request.Content,
                ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("reports")]
    [ProducesResponseType(typeof(IReadOnlyList<ReconciliationReportResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] int limit, CancellationToken ct)
    {
        var (_, rejection) = await RequireOperationsAsync(ct);
        if (rejection is not null)
            return rejection;

        return Ok(await _reconciliation.ListAsync(limit <= 0 ? 30 : limit, ct));
    }

    [HttpGet("reports/{id:guid}")]
    [ProducesResponseType(typeof(ReconciliationReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var (_, rejection) = await RequireOperationsAsync(ct);
        if (rejection is not null)
            return rejection;

        var report = await _reconciliation.GetAsync(id, ct);
        return report is null
            ? NotFound(new { error = $"Reconciliation report '{id}' was not found." })
            : Ok(report);
    }

    private Task<(Guid UserId, IActionResult? Rejection)> RequireOperationsAsync(CancellationToken ct)
        => OperatorGate.RequireRoleAsync(
            Request,
            _environment,
            _users,
            "an operations user or an administrator",
            ct,
            UserRole.Operations,
            UserRole.Admin);
}
