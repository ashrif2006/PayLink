using System.Globalization;
using System.Text;

namespace PayLink.Api.Modules.Billers.Gateways;

/// <summary>
/// Adapter for TopUpNet (mobile top-up), which speaks one pipe-delimited line of text (US-15).
/// inquiry: topupnet|account|amount|status   (status 0 outstanding, 1 already paid, 2 refused)
/// pay:     topupnet|account|OK|reference  or  topupnet|account|FAIL|reason
/// </summary>
public sealed class TopUpNetGateway : IBillerGateway
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public TopUpNetGateway(HttpClient http, string baseUrl)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public string BillerId => BillerCodes.TopUpNet;

    public async Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var account = accountNumber.Trim();
        var url = $"{_baseUrl}/topupnet/inquiry?account={Uri.EscapeDataString(account)}";

        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        var line = (await response.Content.ReadAsStringAsync(ct)).Trim();
        var parts = line.Split('|');
        if (parts.Length < 4)
            throw new InvalidOperationException($"TopUpNet returned an unexpected inquiry line: '{line}'.");

        // BillInquiry has no "refused" flag: an account the biller will not serve is an error, not a bill.
        if (parts[3] == "2")
            throw new InvalidOperationException($"TopUpNet refused the inquiry for account {parts[1]}.");

        var amount = decimal.TryParse(parts[2], NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new InvalidOperationException($"TopUpNet returned an amount that is not a number: '{parts[2]}'.");

        // TopUpNet's line carries no customer name.
        return new BillInquiry(BillerId, parts[1], amount, null, parts[3] == "1");
    }

    public async Task<BillPaymentResult> PayAsync(
        string accountNumber,
        decimal amount,
        string reference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var account = accountNumber.Trim();
        var body = $"{account}|{amount.ToString("0.00", CultureInfo.InvariantCulture)}|{reference}";

        using var content = new StringContent(body, Encoding.UTF8, "text/plain");
        using var response = await _http.PostAsync($"{_baseUrl}/topupnet/pay", content, ct);
        response.EnsureSuccessStatusCode();

        var line = (await response.Content.ReadAsStringAsync(ct)).Trim();
        var parts = line.Split('|');
        if (parts.Length < 3)
            throw new InvalidOperationException($"TopUpNet returned an unexpected payment line: '{line}'.");

        if (string.Equals(parts[2], "OK", StringComparison.OrdinalIgnoreCase))
            return new BillPaymentResult(true, parts.Length > 3 ? parts[3] : null, null);

        var reason = parts.Length > 3 && parts[3].Length > 0
            ? parts[3]
            : "TopUpNet refused the payment.";

        return new BillPaymentResult(false, null, reason);
    }
}
