using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace PayLink.Api.Modules.Billers.Gateways;

/// <summary>
/// Adapter for AquaCo (water), which speaks XML (US-15).
/// It builds the request document and reads the answer with <see cref="XDocument"/>, then
/// translates both into the module's own types.
/// </summary>
public sealed class AquaCoGateway : IBillerGateway
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public AquaCoGateway(HttpClient http, string baseUrl)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public string BillerId => BillerCodes.AquaCo;

    public async Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var account = accountNumber.Trim();
        var url = $"{_baseUrl}/aquaco/inquiry?account={Uri.EscapeDataString(account)}";

        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        var document = XDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = document.Root
            ?? throw new InvalidOperationException("AquaCo returned an empty inquiry response.");

        // BillInquiry has no "refused" flag: an account the biller will not serve is an error, not a bill.
        if (string.Equals(root.Element("Status")?.Value, "refused", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"AquaCo refused the inquiry: {root.Element("Reason")?.Value}");

        var alreadyPaid = bool.TryParse(root.Element("AlreadyPaid")?.Value, out var paid) && paid;

        return new BillInquiry(
            BillerId,
            root.Element("Account")?.Value ?? account,
            ParseAmount(root.Element("Amount")?.Value),
            root.Element("Customer")?.Value,
            alreadyPaid);
    }

    public async Task<BillPaymentResult> PayAsync(
        string accountNumber,
        decimal amount,
        string reference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var requestXml = new XDocument(
            new XElement("BillPayment",
                new XElement("Account", accountNumber.Trim()),
                new XElement("Amount", amount.ToString("0.00", CultureInfo.InvariantCulture)),
                new XElement("Reference", reference)))
            .ToString();

        using var content = new StringContent(requestXml, Encoding.UTF8, "application/xml");
        using var response = await _http.PostAsync($"{_baseUrl}/aquaco/pay", content, ct);
        response.EnsureSuccessStatusCode();

        var document = XDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = document.Root
            ?? throw new InvalidOperationException("AquaCo returned an empty payment response.");

        var success = bool.TryParse(root.Element("Success")?.Value, out var ok) && ok;
        var billerReference = root.Element("Reference")?.Value;
        var failureReason = root.Element("Reason")?.Value;

        return new BillPaymentResult(
            success,
            string.IsNullOrWhiteSpace(billerReference) ? null : billerReference,
            string.IsNullOrWhiteSpace(failureReason) ? null : failureReason);
    }

    private static decimal ParseAmount(string? value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? amount
            : throw new InvalidOperationException($"AquaCo returned an amount that is not a number: '{value}'.");
}
