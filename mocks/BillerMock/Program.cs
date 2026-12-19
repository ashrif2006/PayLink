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

app.Run();
