namespace PayLink.Api.Modules.Billers;

public interface IBillerGateway
{
    string BillerId { get; }
    Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default);
    Task<BillPaymentResult> PayAsync(string accountNumber, decimal amount, string reference, CancellationToken ct = default);
}

public record BillInquiry(
    string BillerId,
    string AccountNumber,
    decimal Amount,
    string? CustomerName,
    bool AlreadyPaid);

public record BillPaymentResult(
    bool Success,
    string? BillerReference,
    string? FailureReason);