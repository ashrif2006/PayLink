namespace PayLink.Api.Modules.Billers.Gateways;

public class NetCoGateway : IBillerGateway
{
    public string BillerId => BillerCodes.NetCo;

    public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: Parse CSV response (e.g. account,customer,amount,alreadyPaid) when sandbox endpoint is ready.
        return Task.FromResult(new BillInquiry("netco", accountNumber, 200m, "NetCo Subscriber", false));
    }

    public Task<BillPaymentResult> PayAsync(string accountNumber, decimal amount, string reference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: Parse CSV payment result when sandbox endpoint is ready.
        return Task.FromResult(new BillPaymentResult(true, $"NET-{reference}", null));
    }
}