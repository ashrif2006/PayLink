using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Common;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Payments;

[ApiController]
[Route("api/payments")]
public sealed class PaymentsController : ControllerBase
{
    private readonly IPaymentService _payments;
    private readonly IUserDirectory _users;
    private readonly IWebHostEnvironment _environment;

    public PaymentsController(
        IPaymentService payments,
        IUserDirectory users,
        IWebHostEnvironment environment)
    {
        _payments = payments;
        _users = users;
        _environment = environment;
    }

    [HttpPost]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] PaymentRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? string.Empty;
            var result = await _payments.ProcessAsync(userId, idempotencyKey, request, ct);

            if (result.Payment.Status is PaymentStatus.Initiated or
                PaymentStatus.FundsHeld or PaymentStatus.SentToBiller or PaymentStatus.Unknown)
            {
                return AcceptedAtAction(
                    nameof(GetById),
                    new { id = result.Payment.Id },
                    result.Payment);
            }

            if (result.Payment.Status is PaymentStatus.Rejected or
                PaymentStatus.Failed or PaymentStatus.Refunded)
            {
                return UnprocessableEntity(result.Payment);
            }

            if (result.IsReplay)
                return Ok(result.Payment);

            return CreatedAtAction(
                nameof(GetById),
                new { id = result.Payment.Id },
                result.Payment);
        }
        catch (PaymentValidationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (PaymentServiceNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (PaymentIdempotencyConflictException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (BillerGatewayUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentResponse>> GetById(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            return Ok(await _payments.GetAsync(userId, id, ct));
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (PaymentNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    /// <summary>US-20 / UC-15: support searches payment history.</summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(IReadOnlyList<PaymentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Search(
        [FromQuery] string? reference,
        [FromQuery] Guid? userId,
        [FromQuery] PaymentStatus? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int limit,
        CancellationToken ct)
    {
        var (_, rejection) = await OperatorGate.RequireRoleAsync(
            Request,
            _environment,
            _users,
            "support or an administrator",
            ct,
            UserRole.Support,
            UserRole.Admin);
        if (rejection is not null)
            return rejection;

        var query = new PaymentSearchQuery(
            reference,
            userId,
            status,
            from,
            to,
            limit <= 0 ? 50 : limit);

        return Ok(await _payments.SearchAsync(query, ct));
    }

    [HttpPost("{id:guid}/refund")]
    [ProducesResponseType(typeof(PaymentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Refund(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            return Ok(await _payments.RefundAsync(userId, id, ct));
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (PaymentNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (PaymentNotRefundableException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    private bool TryGetUserId(out Guid userId)
    {
        userId = Guid.Empty;
        if (!_environment.IsDevelopment())
            return false;

        return Guid.TryParse(Request.Headers["X-User-Id"].FirstOrDefault(), out userId);
    }
}
