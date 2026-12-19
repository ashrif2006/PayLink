using Microsoft.AspNetCore.Mvc;
using PayLink.Api.Modules.Fees;

namespace PayLink.Api.Modules.Billers;

public sealed record BillerServiceEntry(
    Guid BillerServiceId,
    string ServiceName,
    string RequiredFields,
    decimal MinAmount,
    decimal MaxAmount);

public sealed record BillerCatalogEntry(
    string BillerCode,
    string BillerName,
    string Protocol,
    IReadOnlyList<BillerServiceEntry> Services);

public sealed record BillInquiryRequest(Guid BillerServiceId, string AccountNumber);

public sealed record BillInquiryResponse(
    string BillerCode,
    string ServiceName,
    string AccountNumber,
    decimal BillAmount,
    decimal Fee,
    decimal TotalPayable,
    string? CustomerName,
    bool AlreadyPaid);

/// <summary>US-07 (catalog) and US-08 (bill inquiry) endpoints of the Biller Catalog module.</summary>
[ApiController]
[Route("api/billers")]
public sealed class BillersController : ControllerBase
{
    private static readonly TimeSpan BillerRequestTimeout = TimeSpan.FromSeconds(10);

    private readonly IBillerCatalog _catalog;
    private readonly IBillerGatewayFactory _gateways;
    private readonly IFeeCalculator _fees;
    private readonly IWebHostEnvironment _environment;

    public BillersController(
        IBillerCatalog catalog,
        IBillerGatewayFactory gateways,
        IFeeCalculator fees,
        IWebHostEnvironment environment)
    {
        _catalog = catalog;
        _gateways = gateways;
        _fees = fees;
        _environment = environment;
    }

    /// <summary>US-07: every active biller with its services, amounts and required input fields.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<BillerCatalogEntry>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<BillerCatalogEntry>>> List(CancellationToken ct)
    {
        if (!TryGetUserId(out _))
            return Unauthorized();

        var services = await _catalog.ListServicesAsync(ct);

        var billers = services
            .GroupBy(s => new { s.BillerCode, s.BillerName, s.Protocol })
            .OrderBy(g => g.Key.BillerCode)
            .Select(g => new BillerCatalogEntry(
                g.Key.BillerCode,
                g.Key.BillerName,
                g.Key.Protocol,
                g.Select(s => new BillerServiceEntry(
                        s.BillerServiceId,
                        s.ServiceName,
                        s.RequiredFields,
                        s.MinAmount,
                        s.MaxAmount))
                    .ToList()))
            .ToList();

        return Ok(billers);
    }

    /// <summary>US-08: asks the biller for the bill amount and previews the service fee.</summary>
    [HttpPost("inquiry")]
    [ProducesResponseType(typeof(BillInquiryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<BillInquiryResponse>> Inquiry(
        BillInquiryRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(out _))
            return Unauthorized();

        if (request.BillerServiceId == Guid.Empty)
            return BadRequest(new { error = "A biller service is required." });

        if (string.IsNullOrWhiteSpace(request.AccountNumber))
            return BadRequest(new { error = "An account number is required." });

        var service = await _catalog.FindServiceAsync(request.BillerServiceId, ct);
        if (service is null)
            return NotFound(new { error = $"Biller service '{request.BillerServiceId}' was not found." });

        IBillerGateway gateway;
        try
        {
            gateway = _gateways.Get(service.BillerCode);
        }
        catch (KeyNotFoundException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }

        BillInquiry inquiry;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(BillerRequestTimeout);
            inquiry = await gateway
                .InquiryAsync(request.AccountNumber.Trim(), timeoutCts.Token)
                .WaitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return StatusCode(
                StatusCodes.Status504GatewayTimeout,
                new { error = $"Biller '{service.BillerCode}' did not answer the inquiry in time." });
        }

        // A zero bill carries no fee, and the fee calculator rejects non-positive amounts.
        var fee = inquiry.Amount > 0
            ? await _fees.CalculateAsync(service.BillerServiceId, inquiry.Amount, ct)
            : 0m;

        return Ok(new BillInquiryResponse(
            service.BillerCode,
            service.ServiceName,
            inquiry.AccountNumber,
            inquiry.Amount,
            fee,
            inquiry.Amount + fee,
            inquiry.CustomerName,
            inquiry.AlreadyPaid));
    }

    // TODO: dev-only, same as WalletsController and PaymentsController, until the caller comes from a token.
    private bool TryGetUserId(out Guid userId)
    {
        userId = Guid.Empty;
        if (!_environment.IsDevelopment()) return false;
        return Guid.TryParse(Request.Headers["X-User-Id"].FirstOrDefault(), out userId);
    }
}
