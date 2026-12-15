namespace PayLink.Api.Modules.Billers.Gateways;

public class TopUpNetGateway : IBillerGateway
{
    public string BillerId => BillerCodes.TopUpNet;

    public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: Parse custom wire format (e.g. pipe-delimited "topupnet|010...|75.00|0") when sandbox endpoint is ready.
        return Task.FromResult(new BillInquiry("topupnet", accountNumber, 75m, "TopUp Line", false));
    }

    public Task<BillPaymentResult> PayAsync(string accountNumber, decimal amount, string reference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: Parse custom response format when sandbox endpoint is ready.
        return Task.FromResult(new BillPaymentResult(true, $"TOP-{reference}", null));
    }
}