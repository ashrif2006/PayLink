namespace PayLink.Api.Modules.Billers.Gateways;

public class AquaCoGateway : IBillerGateway
{
    public string BillerId => BillerCodes.AquaCo;

    public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: Send/parse XML payload (e.g. XDocument / XmlSerializer) when sandbox endpoint is ready.
        // Example raw XML shape: <BillInquiry><Account>...</Account><Amount>150.00</Amount><Paid>false</Paid></BillInquiry>
        return Task.FromResult(new BillInquiry("aquaco", accountNumber, 150m, "Aqua Customer", false));
    }

    public Task<BillPaymentResult> PayAsync(string accountNumber, decimal amount, string reference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: Build/parse XML response when sandbox endpoint is ready.
        return Task.FromResult(new BillPaymentResult(true, $"AQC-{reference}", null));
    }
}