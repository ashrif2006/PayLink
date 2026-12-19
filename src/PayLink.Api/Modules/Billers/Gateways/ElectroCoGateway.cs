using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PayLink.Api.Modules.Billers.Gateways;

/// <summary>
/// Adapter for ElectroCo (electricity), which speaks REST/JSON (US-15).
/// It owns ElectroCo's JSON request and response shapes and translates them into the module's
/// <see cref="BillInquiry"/> and <see cref="BillPaymentResult"/>, so nothing outside this file
/// knows what ElectroCo's payload looks like.
/// </summary>
public sealed class ElectroCoGateway : IBillerGateway
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public ElectroCoGateway(HttpClient http, string baseUrl)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public string BillerId => BillerCodes.ElectroCo;

    public async Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var account = accountNumber.Trim();
        var url = $"{_baseUrl}/electroco/inquiry?account={Uri.EscapeDataString(account)}";

        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        var bill = await response.Content.ReadFromJsonAsync<ElectroCoBill>(ct)
            ?? throw new InvalidOperationException("ElectroCo returned an empty inquiry response.");

        // BillInquiry has no "refused" flag: an account the biller will not serve is an error, not a bill.
        if (string.Equals(bill.Status, "refused", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"ElectroCo refused the inquiry: {bill.Reason}");

        return new BillInquiry(
            BillerId,
            bill.Account ?? account,
            bill.Amount,
            bill.CustomerName,
            bill.AlreadyPaid);
    }

    public async Task<BillPaymentResult> PayAsync(
        string accountNumber,
        decimal amount,
        string reference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var url = $"{_baseUrl}/electroco/pay";
        var request = new ElectroCoPayment(accountNumber.Trim(), amount, reference);

        using var response = await _http.PostAsJsonAsync(url, request, ct);
        response.EnsureSuccessStatusCode();

        var receipt = await response.Content.ReadFromJsonAsync<ElectroCoReceipt>(ct)
            ?? throw new InvalidOperationException("ElectroCo returned an empty payment response.");

        return new BillPaymentResult(receipt.Success, receipt.BillerReference, receipt.Reason);
    }

    // ElectroCo's wire format, private to this adapter.
    private sealed class ElectroCoBill
    {
        [JsonPropertyName("account")] public string? Account { get; set; }
        [JsonPropertyName("customerName")] public string? CustomerName { get; set; }
        [JsonPropertyName("amount")] public decimal Amount { get; set; }
        [JsonPropertyName("alreadyPaid")] public bool AlreadyPaid { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
    }

    private sealed class ElectroCoReceipt
    {
        [JsonPropertyName("success")] public bool Success { get; set; }
        [JsonPropertyName("billerReference")] public string? BillerReference { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
    }

    private sealed record ElectroCoPayment(
        [property: JsonPropertyName("account")] string Account,
        [property: JsonPropertyName("amount")] decimal Amount,
        [property: JsonPropertyName("reference")] string Reference);
}
