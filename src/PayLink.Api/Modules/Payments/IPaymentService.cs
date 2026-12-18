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
}
