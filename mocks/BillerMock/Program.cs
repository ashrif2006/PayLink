using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using BillerMock;

// A stand-in for the four external billers. One endpoint per protocol, each answering in the
// biller's own format, so the PayLink adapters make a real HTTP call and a real translation.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok("ok"));

// ------------------------------------------------------- ElectroCo: REST / JSON
app.MapGet("/electroco/inquiry", (string account) =>
{
    var bill = BillFixtures.For(BillFixtures.ElectroCoAmount, "Ahmed Ashraf", account);
    return Results.Json(new
    {
        account = bill.Account,
        customerName = bill.CustomerName,
        amount = bill.Amount,
        alreadyPaid = bill.Status == BillStatus.AlreadyPaid,
        status = BillFixtures.Wire(bill.Status),
        reason = bill.Reason
    });
});

app.MapPost("/electroco/pay", async (HttpRequest request) =>
{
    using var body = await JsonDocument.ParseAsync(request.Body);
    var account = body.RootElement.GetProperty("account").GetString() ?? string.Empty;
    var reference = body.RootElement.GetProperty("reference").GetString() ?? string.Empty;
    var outcome = BillFixtures.Pay(account, "ELC", reference);

    return Results.Json(new
    {
        success = outcome.Success,
        billerReference = outcome.BillerReference,
        reason = outcome.Reason
    });
});

// ------------------------------------------------------- AquaCo: XML
app.MapGet("/aquaco/inquiry", (string account) =>
{
    var bill = BillFixtures.For(BillFixtures.AquaCoAmount, "Aqua Customer", account);
    var xml = new XDocument(
        new XElement("BillInquiry",
            new XElement("Account", bill.Account),
            new XElement("Customer", bill.CustomerName),
            new XElement("Amount", bill.Amount.ToString("0.00", CultureInfo.InvariantCulture)),
            new XElement("AlreadyPaid", bill.Status == BillStatus.AlreadyPaid ? "true" : "false"),
            new XElement("Status", BillFixtures.Wire(bill.Status)),
            bill.Reason is null ? null : new XElement("Reason", bill.Reason)))
        .ToString();

    return Results.Text(xml, "application/xml");
});

app.MapPost("/aquaco/pay", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var requestXml = XDocument.Parse(await reader.ReadToEndAsync());
    var account = requestXml.Root?.Element("Account")?.Value ?? string.Empty;
    var reference = requestXml.Root?.Element("Reference")?.Value ?? string.Empty;
    var outcome = BillFixtures.Pay(account, "AQC", reference);

    var xml = new XDocument(
        new XElement("BillPayment",
            new XElement("Success", outcome.Success ? "true" : "false"),
            new XElement("Reference", outcome.BillerReference ?? string.Empty),
            new XElement("Reason", outcome.Reason ?? string.Empty)))
        .ToString();

    return Results.Text(xml, "application/xml");
});

// ------------------------------------------------------- TopUpNet: pipe-delimited text
// inquiry: topupnet|<account>|<amount>|<status>   status 0 outstanding, 1 already paid, 2 refused
// pay:     topupnet|<account>|OK|<reference>  or  topupnet|<account>|FAIL|<reason>
app.MapGet("/topupnet/inquiry", (string account) =>
{
    var bill = BillFixtures.For(BillFixtures.TopUpNetAmount, "TopUp Line", account);
    var statusCode = bill.Status switch
    {
        BillStatus.AlreadyPaid => "1",
        BillStatus.Refused => "2",
        _ => "0"
    };

    var text = string.Join('|', "topupnet", bill.Account,
        bill.Amount.ToString("0.00", CultureInfo.InvariantCulture), statusCode);

    return Results.Text(text, "text/plain");
});

app.MapPost("/topupnet/pay", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var parts = (await reader.ReadToEndAsync()).Trim().Split('|');
    var account = parts.Length > 0 ? parts[0] : string.Empty;
    var reference = parts.Length > 2 ? parts[2] : string.Empty;
    var outcome = BillFixtures.Pay(account, "TOP", reference);

    var text = outcome.Success
        ? string.Join('|', "topupnet", account, "OK", outcome.BillerReference ?? string.Empty)
        : string.Join('|', "topupnet", account, "FAIL", outcome.Reason ?? string.Empty);

    return Results.Text(text, "text/plain");
});

// ------------------------------------------------------- NetCo: CSV with a header row
app.MapGet("/netco/inquiry", (string account) =>
{
    var bill = BillFixtures.For(BillFixtures.NetCoAmount, "NetCo Subscriber", account);
    var csv = new StringBuilder()
        .AppendLine("account,customer,amount,status")
        .AppendLine(string.Join(',', bill.Account, bill.CustomerName,
            bill.Amount.ToString("0.00", CultureInfo.InvariantCulture), BillFixtures.Wire(bill.Status)))
        .ToString();

    return Results.Text(csv, "text/csv");
});

app.MapPost("/netco/pay", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var lines = (await reader.ReadToEndAsync()).Trim().Split('\n');
    var values = lines.Length > 0 ? lines[0].TrimEnd('\r').Split(',') : Array.Empty<string>();
    var account = values.Length > 0 ? values[0] : string.Empty;
    var reference = values.Length > 2 ? values[2] : string.Empty;
    var outcome = BillFixtures.Pay(account, "NET", reference);

    var csv = new StringBuilder()
        .AppendLine("account,success,reference,reason")
        .AppendLine(string.Join(',', account, outcome.Success ? "true" : "false",
            outcome.BillerReference ?? string.Empty, outcome.Reason ?? string.Empty))
        .ToString();

    return Results.Text(csv, "text/csv");
});

// ------------------------------------------------------- ElectroCo v2: signed JSON, piasters
// Change request (brief section 2.4). Field names changed, amounts are whole piasters, and every
// request must carry X-ElectroCo-Signature = HMAC-SHA256(key, timestamp \n METHOD \n pathAndQuery \n body).
var electroCoV2Key = builder.Configuration["ElectroCoSigningKey"]
    ?? "dev-electroco-signing-key-change-me";

app.MapGet("/electroco/v2/bill-inquiry", (HttpRequest request, string meter) =>
{
    if (!HasValidSignature(request, electroCoV2Key, string.Empty))
        return Results.Json(new { error = "invalid or missing signature" }, statusCode: 401);

    var bill = BillFixtures.For(BillFixtures.ElectroCoAmount, "Ahmed Ashraf", meter);

    return Results.Json(new
    {
        meterNumber = bill.Account,
        customer = bill.CustomerName,
        amountDuePiasters = (long)(bill.Amount * 100m),
        state = bill.Status switch
        {
            BillStatus.AlreadyPaid => "settled",
            BillStatus.Refused => "blocked",
            _ => "unpaid"
        },
        note = bill.Reason
    });
});

app.MapPost("/electroco/v2/settle", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var raw = await reader.ReadToEndAsync();

    if (!HasValidSignature(request, electroCoV2Key, raw))
        return Results.Json(new { error = "invalid or missing signature" }, statusCode: 401);

    using var body = JsonDocument.Parse(raw);
    var meter = body.RootElement.GetProperty("meterNumber").GetString() ?? string.Empty;
    var paymentRef = body.RootElement.GetProperty("paymentRef").GetString() ?? string.Empty;
    var amountPiasters = body.RootElement.GetProperty("amountPiasters").GetInt64();
    var outcome = BillFixtures.Pay(meter, "ELC2", paymentRef);

    return Results.Json(new
    {
        accepted = outcome.Success,
        providerRef = outcome.BillerReference,
        declineReason = outcome.Reason,
        amountPiasters
    });
});

// What the v2 biller checks on every request. Same canonical string as ElectroCoGatewayV2.Sign.
static bool HasValidSignature(HttpRequest request, string key, string body)
{
    var timestamp = request.Headers["X-ElectroCo-Timestamp"].ToString();
    var signature = request.Headers["X-ElectroCo-Signature"].ToString();

    if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(signature))
        return false;

    var payload = string.Join('\n',
        timestamp,
        request.Method.ToUpperInvariant(),
        $"{request.Path}{request.QueryString}",
        body);

    using var hmac = new System.Security.Cryptography.HMACSHA256(
        Encoding.UTF8.GetBytes(key));
    var expected = Convert.ToHexString(hmac.ComputeHash(
        Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

    return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(expected),
        Encoding.UTF8.GetBytes(signature.ToLowerInvariant()));
}

app.Run();
