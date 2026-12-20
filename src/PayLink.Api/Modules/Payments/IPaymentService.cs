namespace PayLink.Api.Modules.Payments;

public interface IPaymentService
{
    Task<PaymentProcessingResult> ProcessAsync(
        Guid userId,
        string idempotencyKey,
        PaymentRequest request,
        CancellationToken ct = default);

    Task<PaymentResponse> GetAsync(
        Guid userId,
        Guid paymentId,
        CancellationToken ct = default);

    /// <summary>
    /// US-20 / UC-15: support searches payments by reference, customer, status or date and gets each
    /// payment with its full transition history. No ownership filter.
    /// </summary>
    Task<IReadOnlyList<PaymentResponse>> SearchAsync(
        PaymentSearchQuery query,
        CancellationToken ct = default);

    /// <summary>
    /// Refunds a completed payment to the customer's wallet and moves it to Refunded. Only a
    /// Completed payment can be refunded; the refund itself is one ledger entry, once.
    /// </summary>
    Task<PaymentResponse> RefundAsync(
        Guid userId,
        Guid paymentId,
        CancellationToken ct = default);
}
