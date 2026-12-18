using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PayLink.Api.Data;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Fraud;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Modules.Payments;

public sealed class PaymentService : IPaymentService
{
    private const int MaxIdempotencyKeyLength = 100;
    private const int MaxReasonLength = 500;
    private const decimal MinimumPaymentAmount = 5m;
    private const decimal MaximumPaymentAmount = 10000m;
    private static readonly TimeSpan BillerRequestTimeout = TimeSpan.FromSeconds(10);

    private readonly AppDbContext _db;
    private readonly IUserDirectory _users;
    private readonly IWalletLedger _wallet;
    private readonly IBillerCatalog _billers;
    private readonly IBillerGatewayFactory _gatewayFactory;
    private readonly IFeeCalculator _fees;
    private readonly IFraudChecker _fraud;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        AppDbContext db,
        IUserDirectory users,
        IWalletLedger wallet,
        IBillerCatalog billers,
        IBillerGatewayFactory gatewayFactory,
        IFeeCalculator fees,
        IFraudChecker fraud,
        ILogger<PaymentService> logger)
    {
        _db = db;
        _users = users;
        _wallet = wallet;
        _billers = billers;
        _gatewayFactory = gatewayFactory;
        _fees = fees;
        _fraud = fraud;
        _logger = logger;
    }

    public async Task<PaymentProcessingResult> ProcessAsync(
        Guid userId,
        string idempotencyKey,
        PaymentRequest request,
        CancellationToken ct = default)
    {
        var normalizedKey = ValidateRequest(userId, idempotencyKey, request);
        var accountNumber = request.AccountNumber.Trim();
        var requestHash = ComputeRequestHash(userId, request, accountNumber);

        var existing = await FindByIdempotencyKeyAsync(userId, normalizedKey, ct);
        if (existing is not null)
            return await ReplayOrConflictAsync(existing, requestHash, ct);

        if (await _users.GetAsync(userId, ct) is null)
            throw new UserNotFoundException(userId);

        if (request.AgentId is Guid agentId)
        {
            var agent = await _users.GetAsync(agentId, ct);
            if (agent is null || agent.Role != UserRole.Agent)
                throw new PaymentValidationException("The specified agent is invalid.");
        }

        var billerService = await _billers.FindServiceAsync(request.BillerServiceId, ct);
        if (billerService is null)
            throw new PaymentServiceNotFoundException(request.BillerServiceId);

        if (request.Amount < Math.Max(MinimumPaymentAmount, billerService.MinAmount) ||
            request.Amount > Math.Min(MaximumPaymentAmount, billerService.MaxAmount))
        {
            throw new PaymentValidationException(
                $"Amount must be between {Math.Max(MinimumPaymentAmount, billerService.MinAmount)} " +
                $"and {Math.Min(MaximumPaymentAmount, billerService.MaxAmount)}.");
        }

        IBillerGateway gateway;
        try
        {
            gateway = _gatewayFactory.Get(billerService.BillerCode);
        }
        catch (KeyNotFoundException ex)
        {
            throw new BillerGatewayUnavailableException(billerService.BillerCode, ex);
        }

        var fee = await _fees.CalculateAsync(request.BillerServiceId, request.Amount, ct);
        if (fee < 0 || decimal.Round(fee, 2, MidpointRounding.AwayFromZero) != fee)
            throw new InvalidOperationException("The fee calculator returned an invalid fee.");

        var fraudResult = await _fraud.CheckAsync(userId, request.Amount, ct);
        var balance = await _wallet.GetBalanceAsync(userId, ct);
        if (!string.Equals(balance.Currency, "EGP", StringComparison.OrdinalIgnoreCase))
            throw new PaymentValidationException("Payments are only supported in EGP.");

        var payment = new Payment(
            userId,
            balance.WalletId,
            request.BillerServiceId,
            normalizedKey,
            requestHash,
            request.Amount,
            fee,
            request.AgentId,
            balance.Currency);

        var rejectionReason = fraudResult.IsAllowed
            ? null
            : LimitReason(fraudResult.Reason ?? "Payment was rejected by a fraud check.");
        var insufficientBalance = false;

        try
        {
            await ExecuteInTransactionAsync(async () =>
            {
                _db.Payments.Add(payment);
                _db.PaymentEvents.Add(new PaymentEvent(
                    payment.Id,
                    null,
                    PaymentStatus.Initiated));
                await _db.SaveChangesAsync(ct);

                if (rejectionReason is not null)
                {
                    await TransitionWithinTransactionAsync(
                        payment.Id,
                        PaymentStatus.Rejected,
                        rejectionReason,
                        ct);
                    return;
                }

                try
                {
                    await _wallet.HoldAsync(
                        userId,
                        payment.TotalAmount,
                        payment.Id,
                        payment.Id.ToString("N"),
                        ct);
                }
                catch (InvalidOperationException)
                {
                    insufficientBalance = true;
                    await TransitionWithinTransactionAsync(
                        payment.Id,
                        PaymentStatus.Rejected,
                        "Insufficient available wallet balance.",
                        ct);
                    return;
                }

                await TransitionWithinTransactionAsync(
                    payment.Id,
                    PaymentStatus.FundsHeld,
                    null,
                    ct);
            }, ct);
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            existing = await FindByIdempotencyKeyAsync(userId, normalizedKey, ct);
            if (existing is null)
                throw;

            return await ReplayOrConflictAsync(existing, requestHash, ct);
        }

        if (rejectionReason is not null || insufficientBalance)
            return await ResultAsync(payment.Id, false, ct);

        await TransitionAndSaveAsync(payment.Id, PaymentStatus.SentToBiller, null, ct);

        BillPaymentResult billerResult;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(BillerRequestTimeout);
            billerResult = await gateway.PayAsync(
                    accountNumber,
                    request.Amount,
                    payment.Id.ToString("N"),
                    timeoutCts.Token)
                .WaitAsync(timeoutCts.Token)
                ?? throw new InvalidOperationException("The biller returned no payment result.");
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogWarning(ex, "Biller outcome is uncertain for payment {PaymentId}.", payment.Id);
            await MarkUnknownAsync(payment.Id, CancellationToken.None);
            return await ResultAsync(payment.Id, false, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Biller outcome is uncertain for payment {PaymentId}.", payment.Id);
            await MarkUnknownAsync(payment.Id, CancellationToken.None);
            return await ResultAsync(payment.Id, false, CancellationToken.None);
        }

        if (billerResult.Success)
        {
            try
            {
                await CompleteAndCaptureAsync(
                    payment.Id,
                    userId,
                    payment.TotalAmount,
                    billerResult.BillerReference,
                    ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not capture confirmed payment {PaymentId}.", payment.Id);
                await MarkUnknownAfterSettlementErrorAsync(payment.Id);
            }

            return await ResultAsync(payment.Id, false, CancellationToken.None);
        }

        try
        {
            await FailAndReleaseAsync(
                payment.Id,
                userId,
                payment.TotalAmount,
                "The biller declined the payment.",
                billerResult.BillerReference,
                ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not release funds after biller rejection for payment {PaymentId}.", payment.Id);
            await MarkUnknownAfterSettlementErrorAsync(payment.Id);
        }

        return await ResultAsync(payment.Id, false, CancellationToken.None);
    }

    public async Task<PaymentResponse> GetAsync(
        Guid userId,
        Guid paymentId,
        CancellationToken ct = default)
    {
        if (await _users.GetAsync(userId, ct) is null)
            throw new UserNotFoundException(userId);

        var payment = await _db.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                p => p.Id == paymentId && p.InitiatedByUserId == userId,
                ct);

        if (payment is null)
            throw new PaymentNotFoundException(paymentId);

        return await ToResponseAsync(payment, ct);
    }

    private static string ValidateRequest(Guid userId, string idempotencyKey, PaymentRequest request)
    {
        if (userId == Guid.Empty)
            throw new PaymentValidationException("A valid user is required.");
        if (request is null)
            throw new PaymentValidationException("A payment request is required.");
        if (request.BillerServiceId == Guid.Empty)
            throw new PaymentValidationException("A biller service is required.");
        if (string.IsNullOrWhiteSpace(request.AccountNumber))
            throw new PaymentValidationException("An account number is required.");
        if (request.Amount <= 0 ||
            decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) != request.Amount)
        {
            throw new PaymentValidationException("Amount must be positive and have no more than two decimal places.");
        }
        if (request.AgentId == Guid.Empty)
            throw new PaymentValidationException("A valid agent is required.");
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new PaymentValidationException("The Idempotency-Key header is required.");

        var key = idempotencyKey.Trim();
        if (key.Length > MaxIdempotencyKeyLength)
            throw new PaymentValidationException("The Idempotency-Key header cannot exceed 100 characters.");

        return key;
    }

    private static string ComputeRequestHash(Guid userId, PaymentRequest request, string accountNumber)
    {
        var canonicalRequest = JsonSerializer.Serialize(new
        {
            UserId = userId,
            request.BillerServiceId,
            AccountNumber = accountNumber,
            Amount = request.Amount.ToString("G29", CultureInfo.InvariantCulture),
            request.AgentId
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));
    }

    private async Task<Payment?> FindByIdempotencyKeyAsync(
        Guid userId,
        string key,
        CancellationToken ct)
        => await _db.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                p => p.InitiatedByUserId == userId && p.IdempotencyKey == key,
                ct);

    private async Task<PaymentProcessingResult> ReplayOrConflictAsync(
        Payment existing,
        string requestHash,
        CancellationToken ct)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
            throw new PaymentIdempotencyConflictException();

        return await ResultAsync(existing.Id, true, ct);
    }

    private async Task TransitionAndSaveAsync(
        Guid paymentId,
        PaymentStatus next,
        string? reason,
        CancellationToken ct)
    {
        await ExecuteInTransactionAsync(
            () => TransitionWithinTransactionAsync(paymentId, next, reason, ct),
            ct);
    }

    private async Task TransitionWithinTransactionAsync(
        Guid paymentId,
        PaymentStatus next,
        string? reason,
        CancellationToken ct)
    {
        var payment = await _db.Payments.SingleAsync(p => p.Id == paymentId, ct);
        var previousStatus = payment.Status;
        payment.ChangeStatus(next, reason);
        _db.PaymentEvents.Add(new PaymentEvent(paymentId, previousStatus, next, reason));
        await _db.SaveChangesAsync(ct);
    }

    private async Task CompleteAndCaptureAsync(
        Guid paymentId,
        Guid userId,
        decimal totalAmount,
        string? billerReference,
        CancellationToken ct)
    {
        await ExecuteInTransactionAsync(async () =>
        {
            await _wallet.CaptureAsync(
                userId,
                totalAmount,
                paymentId,
                billerReference,
                ct);

            var payment = await _db.Payments.SingleAsync(p => p.Id == paymentId, ct);
            var previousStatus = payment.Status;
            payment.SetBillerReference(billerReference);
            payment.ChangeStatus(PaymentStatus.Completed);
            _db.PaymentEvents.Add(new PaymentEvent(
                paymentId,
                previousStatus,
                PaymentStatus.Completed));
            await _db.SaveChangesAsync(ct);
        }, ct);
    }

    private async Task FailAndReleaseAsync(
        Guid paymentId,
        Guid userId,
        decimal totalAmount,
        string failureReason,
        string? billerReference,
        CancellationToken ct)
    {
        await ExecuteInTransactionAsync(async () =>
        {
            await _wallet.ReleaseAsync(
                userId,
                totalAmount,
                paymentId,
                billerReference,
                ct);

            var payment = await _db.Payments.SingleAsync(p => p.Id == paymentId, ct);
            var previousStatus = payment.Status;
            payment.SetBillerReference(billerReference);
            payment.ChangeStatus(PaymentStatus.Failed, failureReason);
            _db.PaymentEvents.Add(new PaymentEvent(
                paymentId,
                previousStatus,
                PaymentStatus.Failed,
                failureReason));
            await _db.SaveChangesAsync(ct);
        }, ct);
    }

    private async Task MarkUnknownAsync(Guid paymentId, CancellationToken ct)
    {
        await TransitionAndSaveAsync(
            paymentId,
            PaymentStatus.Unknown,
            "The biller outcome could not be confirmed; funds remain held.",
            ct);
    }

    private async Task MarkUnknownAfterSettlementErrorAsync(Guid paymentId)
    {
        _db.ChangeTracker.Clear();
        var current = await _db.Payments
            .AsNoTracking()
            .SingleAsync(p => p.Id == paymentId, CancellationToken.None);

        if (current.Status == PaymentStatus.Completed ||
            current.Status == PaymentStatus.Failed ||
            current.Status == PaymentStatus.Refunded ||
            current.Status == PaymentStatus.Unknown)
        {
            return;
        }

        await MarkUnknownAsync(paymentId, CancellationToken.None);
    }

    private async Task<PaymentProcessingResult> ResultAsync(
        Guid paymentId,
        bool isReplay,
        CancellationToken ct)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .SingleAsync(p => p.Id == paymentId, ct);
        return new PaymentProcessingResult(await ToResponseAsync(payment, ct), isReplay);
    }

    private async Task<PaymentResponse> ToResponseAsync(Payment payment, CancellationToken ct)
    {
        var events = await _db.PaymentEvents
            .AsNoTracking()
            .Where(e => e.PaymentId == payment.Id)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.FromStatus)
            .Select(e => new PaymentEventResponse(
                e.FromStatus,
                e.ToStatus,
                e.Reason,
                e.CreatedAt))
            .ToListAsync(ct);

        return new PaymentResponse(
            payment.Id,
            payment.BillerServiceId,
            payment.Amount,
            payment.Fee,
            payment.TotalAmount,
            payment.Currency,
            payment.Status,
            payment.BillerReference,
            payment.RejectReason,
            payment.CreatedAt,
            events);
    }

    private static string LimitReason(string reason)
        => reason.Length <= MaxReasonLength
            ? reason
            : reason[..MaxReasonLength];

    private async Task ExecuteInTransactionAsync(Func<Task> operation, CancellationToken ct)
    {
        IDbContextTransaction? transaction = null;
        if (_db.Database.IsRelational())
            transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        try
        {
            await operation();
            if (transaction is not null)
                await transaction.CommitAsync(ct);
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }
}
