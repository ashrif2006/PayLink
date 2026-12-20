namespace PayLink.Api.Modules.Payments;

public sealed record PaymentRequest(
    Guid BillerServiceId,
    string AccountNumber,
    decimal Amount,
    Guid? AgentId = null);

public sealed record PaymentEventResponse(
    PaymentStatus? FromStatus,
    PaymentStatus ToStatus,
    string? Reason,
    DateTime CreatedAt);

public sealed record PaymentResponse(
    Guid Id,
    Guid BillerServiceId,
    decimal Amount,
    decimal Fee,
    decimal TotalAmount,
    string Currency,
    PaymentStatus Status,
    string? BillerReference,
    string? RejectReason,
    DateTime CreatedAt,
    IReadOnlyList<PaymentEventResponse> Events);

public sealed record PaymentProcessingResult(
    PaymentResponse Payment,
    bool IsReplay);

/// <summary>US-20 / UC-15: how support searches payment history.</summary>
public sealed record PaymentSearchQuery(
    string? Reference = null,
    Guid? UserId = null,
    PaymentStatus? Status = null,
    DateTime? From = null,
    DateTime? To = null,
    int Limit = 50);
