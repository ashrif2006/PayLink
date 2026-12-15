namespace PayLink.Api.Modules.Billers.Gateways;

public class ElectroCoGateway : IBillerGateway
{
    public string BillerId => BillerCodes.ElectroCo;

    public Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        // TODO: real HTTP call (JSON) when the sandbox URL exists.
        return Task.FromResult(new BillInquiry("electroco", accountNumber, 100m, "Ahmed Ashraf", false));
    }

    public Task<BillPaymentResult> PayAsync(string accountNumber, decimal amount, string reference, CancellationToken ct = default)
        => Task.FromResult(new BillPaymentResult(true, $"ELC-{reference}", null));
}