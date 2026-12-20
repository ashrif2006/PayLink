using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PayLink.Api.Modules.Billers.Gateways;

/// <summary>
/// Adapter for the ElectroCo v2 API (change request, brief section 2.4). Same
/// <see cref="IBillerGateway"/> as v1 and the same <see cref="BillInquiry"/> and
/// <see cref="BillPaymentResult"/> types, so nothing outside Modules/Billers knows which version is
/// in use. Three things changed on the wire only:
/// <list type="bullet">
/// <item>field names (meterNumber, customer, amountDuePiasters, state, providerRef),</item>
/// <item>amounts are integer piasters instead of pounds, converted only here,</item>
/// <item>every request carries an HMAC-SHA256 signature over the timestamp, method, path+query and body.</item>
/// </list>
/// </summary>
public sealed class ElectroCoGatewayV2 : IBillerGateway
{
    public const string SignatureHeader = "X-ElectroCo-Signature";
    public const string TimestampHeader = "X-ElectroCo-Timestamp";

    private const string InquiryPath = "/electroco/v2/bill-inquiry";
    private const string SettlePath = "/electroco/v2/settle";

    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string _signingKey;

    public ElectroCoGatewayV2(HttpClient http, string baseUrl, string signingKey)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(signingKey))
            throw new ArgumentException("An ElectroCo v2 signing key is required.", nameof(signingKey));

        _signingKey = signingKey;
    }

    public string BillerId => BillerCodes.ElectroCo;

    public async Task<BillInquiry> InquiryAsync(string accountNumber, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var account = accountNumber.Trim();
        var pathAndQuery = $"{InquiryPath}?meter={Uri.EscapeDataString(account)}";

        using var request = CreateRequest(HttpMethod.Get, pathAndQuery, body: string.Empty);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var bill = await response.Content.ReadFromJsonAsync<ElectroCoV2Bill>(ct)
            ?? throw new InvalidOperationException("ElectroCo v2 returned an empty inquiry response.");

        // v2 reports a meter it will not serve as state "blocked"; that is an error, not a bill.
        if (string.Equals(bill.State, "blocked", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"ElectroCo v2 refused the inquiry: {bill.Note}");

        return new BillInquiry(
            BillerId,
            bill.MeterNumber ?? account,
            FromPiasters(bill.AmountDuePiasters),
            bill.Customer,
            string.Equals(bill.State, "settled", StringComparison.OrdinalIgnoreCase));
    }

    public async Task<BillPaymentResult> PayAsync(
        string accountNumber,
        decimal amount,
        string reference,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
            throw new ArgumentException("Account number is required.", nameof(accountNumber));

        var settlement = new ElectroCoV2Settlement(
            accountNumber.Trim(),
            ToPiasters(amount),
            reference);

        var body = JsonSerializer.Serialize(settlement);

        using var request = CreateRequest(HttpMethod.Post, SettlePath, body);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var receipt = await response.Content.ReadFromJsonAsync<ElectroCoV2Receipt>(ct)
            ?? throw new InvalidOperationException("ElectroCo v2 returned an empty settlement response.");

        return new BillPaymentResult(receipt.Accepted, receipt.ProviderRef, receipt.DeclineReason);
    }

    /// <summary>Pounds to whole piasters, the only place the unit changes.</summary>
    public static long ToPiasters(decimal amount)
        => (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

    /// <summary>Whole piasters back to pounds.</summary>
    public static decimal FromPiasters(long piasters) => piasters / 100m;

    /// <summary>
    /// The signature ElectroCo v2 expects: HMAC-SHA256 over
    /// <c>timestamp \n METHOD \n pathAndQuery \n body</c>, hex, lowercase.
    /// The timestamp is in the header too, so the biller can reject an old request.
    /// </summary>
    public static string Sign(
        string signingKey,
        string timestamp,
        string method,
        string pathAndQuery,
        string body)
    {
        var payload = string.Join(
            '\n',
            timestamp,
            method.ToUpperInvariant(),
            pathAndQuery,
            body ?? string.Empty);

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)))
            .ToLowerInvariant();
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string pathAndQuery, string body)
    {
        var request = new HttpRequestMessage(method, _baseUrl + pathAndQuery);

        if (method != HttpMethod.Get)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Sign(_signingKey, timestamp, method.Method, pathAndQuery, body);

        request.Headers.Add(TimestampHeader, timestamp);
        request.Headers.Add(SignatureHeader, signature);

        return request;
    }

    // ElectroCo v2's wire format, private to this adapter.
    private sealed class ElectroCoV2Bill
    {
        [JsonPropertyName("meterNumber")] public string? MeterNumber { get; set; }
        [JsonPropertyName("customer")] public string? Customer { get; set; }
        [JsonPropertyName("amountDuePiasters")] public long AmountDuePiasters { get; set; }
        [JsonPropertyName("state")] public string? State { get; set; }
        [JsonPropertyName("note")] public string? Note { get; set; }
    }

    private sealed class ElectroCoV2Receipt
    {
        [JsonPropertyName("accepted")] public bool Accepted { get; set; }
        [JsonPropertyName("providerRef")] public string? ProviderRef { get; set; }
        [JsonPropertyName("declineReason")] public string? DeclineReason { get; set; }
    }

    private sealed record ElectroCoV2Settlement(
        [property: JsonPropertyName("meterNumber")] string MeterNumber,
        [property: JsonPropertyName("amountPiasters")] long AmountPiasters,
        [property: JsonPropertyName("paymentRef")] string PaymentRef);
}
