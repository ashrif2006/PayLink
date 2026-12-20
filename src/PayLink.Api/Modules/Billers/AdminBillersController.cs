using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Common;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Billers;

/// <summary>US-06 / UC-12: administrators add and edit billers and their services.</summary>
[ApiController]
[Route("api/admin/billers")]
public sealed class AdminBillersController : ControllerBase
{
    private readonly IBillerAdministration _billers;
    private readonly IUserDirectory _users;
    private readonly IWebHostEnvironment _environment;

    public AdminBillersController(
        IBillerAdministration billers,
        IUserDirectory users,
        IWebHostEnvironment environment)
    {
        _billers = billers;
        _users = users;
        _environment = environment;
    }

    /// <summary>Every biller, including the disabled ones, with its services.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<BillerAdminEntry>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        return Ok(await _billers.ListAllAsync(ct));
    }

    [HttpPost]
    [ProducesResponseType(typeof(BillerAdminEntry), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateBillerRequest request, CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            var biller = await _billers.CreateBillerAsync(request, ct);
            return StatusCode(StatusCodes.Status201Created, biller);
        }
        catch (DuplicateBillerCodeException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>US-06: disabling a biller stops new payments through it.</summary>
    [HttpPost("{id:guid}/activate")]
    [ProducesResponseType(typeof(BillerAdminEntry), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Activate(Guid id, CancellationToken ct)
        => SetActiveAsync(id, true, ct);

    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType(typeof(BillerAdminEntry), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
        => SetActiveAsync(id, false, ct);

    [HttpPost("{id:guid}/services")]
    [ProducesResponseType(typeof(BillerServiceAdminEntry), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddService(
        Guid id,
        [FromBody] AddBillerServiceRequest request,
        CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            var service = await _billers.AddServiceAsync(id, request, ct);
            return StatusCode(StatusCodes.Status201Created, service);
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

    [HttpPut("services/{serviceId:guid}")]
    [ProducesResponseType(typeof(BillerServiceAdminEntry), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateService(
        Guid serviceId,
        [FromBody] AddBillerServiceRequest request,
        CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            return Ok(await _billers.UpdateServiceAsync(serviceId, request, ct));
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

    private async Task<IActionResult> SetActiveAsync(Guid id, bool isActive, CancellationToken ct)
    {
        var (_, rejection) = await RequireAdminAsync(ct);
        if (rejection is not null)
            return rejection;

        try
        {
            return Ok(await _billers.SetBillerActiveAsync(id, isActive, ct));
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
