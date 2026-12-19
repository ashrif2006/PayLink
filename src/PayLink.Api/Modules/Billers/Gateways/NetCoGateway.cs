using System.Globalization;

namespace PayLink.Api.Modules.Billers.Gateways;

/// <summary>
/// Adapter for NetCo (internet), which answers in CSV with a header row (US-15).
/// Columns are found by header name, so NetCo can reorder them without breaking this adapter.
/// inquiry: account,customer,amount,status   (status outstanding | paid | refused)
/// pay:     account,success,reference,reason
/// </summary>
public sealed class NetCoGateway : IBillerGateway
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public NetCoGateway(HttpClient http, string baseUrl)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public string BillerId => BillerCodes.NetCo;

    public async Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var account = accountNumber.Trim();
        var url = $"{_baseUrl}/netco/inquiry?account={Uri.EscapeDataString(account)}";

        using var response = await _http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();

        var csv = await response.Content.ReadAsStringAsync(ct);
        var (headers, values) = ReadHeaderAndRow(csv);

        var status = Field(headers, values, "status");

        // BillInquiry has no "refused" flag: an account the biller will not serve is an error, not a bill.
        if (string.Equals(status, "refused", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"NetCo refused the inquiry for account {Field(headers, values, "account")}.");

        var amountText = Field(headers, values, "amount");
        var amount = decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new InvalidOperationException($"NetCo returned an amount that is not a number: '{amountText}'.");

        return new BillInquiry(
            BillerId,
            Field(headers, values, "account"),
            amount,
            Field(headers, values, "customer"),
            string.Equals(status, "paid", StringComparison.OrdinalIgnoreCase));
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
        var body = $"{account},{amount.ToString("0.00", CultureInfo.InvariantCulture)},{reference}";

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "text/csv");
        using var response = await _http.PostAsync($"{_baseUrl}/netco/pay", content, ct);
        response.EnsureSuccessStatusCode();

        var csv = await response.Content.ReadAsStringAsync(ct);
        var (headers, values) = ReadHeaderAndRow(csv);

        var success = string.Equals(Field(headers, values, "success"), "true", StringComparison.OrdinalIgnoreCase);
        var billerReference = Field(headers, values, "reference");
        var failureReason = Field(headers, values, "reason");

        return new BillPaymentResult(
            success,
            string.IsNullOrWhiteSpace(billerReference) ? null : billerReference,
            string.IsNullOrWhiteSpace(failureReason) ? null : failureReason);
    }

    /// <summary>Splits the header row and the first data row, trimming spaces around every cell.</summary>
    private static (string[] Headers, string[] Values) ReadHeaderAndRow(string csv)
    {
        var lines = csv.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
            throw new InvalidOperationException($"NetCo returned a CSV without a data row: '{csv}'.");

        return (
            lines[0].Split(',').Select(cell => cell.Trim()).ToArray(),
            lines[1].Split(',').Select(cell => cell.Trim()).ToArray());
    }

    /// <summary>Reads one cell by column name, so the column order does not matter.</summary>
    private static string Field(string[] headers, string[] values, string column)
    {
        var index = Array.FindIndex(headers, h => string.Equals(h, column, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            throw new InvalidOperationException($"NetCo CSV is missing the '{column}' column.");

        return index < values.Length ? values[index] : string.Empty;
    }
}
