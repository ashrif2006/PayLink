// SPEC: brief section 2.4 - the ElectroCo v2 change request (renamed fields, piasters, signing)
// and section 2.6 - the amount stays an exact decimal inside PayLink.
// Covers: v2 inquiry and payment through the adapter, the piasters conversion both ways, the
// signature the biller sees, a rejected signature, and that the v1 adapter is untouched.
// Boundaries: the HTTP failure paths still throw; PaymentService turns that into Unknown.
using System.Net;
using System.Text;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Billers.Gateways;

namespace PayLink.Tests.Billers;

public class ElectroCoV2GatewayTests
{
    private const string BaseUrl = "http://biller.test";
    private const string SigningKey = "test-signing-key";

    private static ElectroCoGatewayV2 CreateGateway(StubHandler handler)
        => new(new HttpClient(handler), BaseUrl, SigningKey);

    [Fact]
    public async Task V2_inquiry_reads_the_renamed_fields_and_converts_piasters()
    {
        var handler = new StubHandler(_ => Json(
            """{ "meterNumber": "123456", "customer": "Ahmed Ashraf", "amountDuePiasters": 10000, "state": "unpaid", "note": null }"""));
        var gateway = CreateGateway(handler);

        var bill = await gateway.InquiryAsync("123456");

        Assert.Equal(BillerCodes.ElectroCo, bill.BillerId);
        Assert.Equal("123456", bill.AccountNumber);
        Assert.Equal(100.00m, bill.Amount);
        Assert.Equal("Ahmed Ashraf", bill.CustomerName);
        Assert.False(bill.AlreadyPaid);
        Assert.Equal("/electroco/v2/bill-inquiry", handler.Requests[0].RequestUri!.AbsolutePath);
        Assert.Equal("?meter=123456", handler.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task V2_inquiry_maps_the_settled_state_to_already_paid()
    {
        var handler = new StubHandler(_ => Json(
            """{ "meterNumber": "000123", "customer": "Ahmed Ashraf", "amountDuePiasters": 10000, "state": "settled", "note": "The bill was already paid." }"""));
        var gateway = CreateGateway(handler);

        var bill = await gateway.InquiryAsync("000123");

        Assert.True(bill.AlreadyPaid);
    }

    [Fact]
    public async Task V2_inquiry_throws_for_a_blocked_meter()
    {
        var handler = new StubHandler(_ => Json(
            """{ "meterNumber": "9001", "amountDuePiasters": 10000, "state": "blocked", "note": "The account is blocked at the biller." }"""));
        var gateway = CreateGateway(handler);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => gateway.InquiryAsync("9001"));

        Assert.Contains("blocked", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task V2_pay_sends_piasters_and_a_signature_over_the_body()
    {
        var handler = new StubHandler(_ => Json(
            """{ "accepted": true, "providerRef": "ELC2-ref1", "declineReason": null }"""));
        var gateway = CreateGateway(handler);

        var result = await gateway.PayAsync("123456", 102.50m, "ref1");

        Assert.True(result.Success);
        Assert.Equal("ELC2-ref1", result.BillerReference);
        Assert.Null(result.FailureReason);

        var request = handler.Requests[0];
        var body = handler.Bodies[0];

        Assert.Equal("/electroco/v2/settle", request.RequestUri!.AbsolutePath);
        Assert.Contains("\"amountPiasters\":10250", body);
        Assert.Contains("\"meterNumber\":\"123456\"", body);
        Assert.Contains("\"paymentRef\":\"ref1\"", body);

        var timestamp = request.Headers.GetValues(ElectroCoGatewayV2.TimestampHeader).Single();
        var signature = request.Headers.GetValues(ElectroCoGatewayV2.SignatureHeader).Single();
        Assert.Equal(
            ElectroCoGatewayV2.Sign(SigningKey, timestamp, "POST", "/electroco/v2/settle", body),
            signature);
    }

    [Fact]
    public async Task V2_inquiry_is_signed_as_well()
    {
        var handler = new StubHandler(_ => Json(
            """{ "meterNumber": "123456", "customer": "Ahmed Ashraf", "amountDuePiasters": 10000, "state": "unpaid" }"""));
        var gateway = CreateGateway(handler);

        await gateway.InquiryAsync("123456");

        var request = handler.Requests[0];
        var timestamp = request.Headers.GetValues(ElectroCoGatewayV2.TimestampHeader).Single();
        var signature = request.Headers.GetValues(ElectroCoGatewayV2.SignatureHeader).Single();

        Assert.Equal(
            ElectroCoGatewayV2.Sign(SigningKey, timestamp, "GET", "/electroco/v2/bill-inquiry?meter=123456", string.Empty),
            signature);
    }

    [Fact]
    public async Task V2_pay_fails_when_the_biller_rejects_the_signature()
    {
        // The mock answers 401 for a missing or wrong signature, so a broken signature is loud.
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var gateway = CreateGateway(handler);

        await Assert.ThrowsAsync<HttpRequestException>(() => gateway.PayAsync("123456", 100m, "ref1"));
    }

    [Fact]
    public async Task V2_pay_maps_a_decline_into_a_failed_result()
    {
        var handler = new StubHandler(_ => Json(
            """{ "accepted": false, "providerRef": null, "declineReason": "The account is blocked at the biller." }"""));
        var gateway = CreateGateway(handler);

        var result = await gateway.PayAsync("9001", 100m, "ref2");

        Assert.False(result.Success);
        Assert.Null(result.BillerReference);
        Assert.Equal("The account is blocked at the biller.", result.FailureReason);
    }

    [Theory]
    [InlineData(350.00, 35000)]
    [InlineData(102.50, 10250)]
    [InlineData(12.34, 1234)]
    [InlineData(0.05, 5)]
    public void Pounds_to_piasters_is_exact(decimal pounds, long piasters)
        => Assert.Equal(piasters, ElectroCoGatewayV2.ToPiasters(pounds));

    [Theory]
    [InlineData(35000, 350.00)]
    [InlineData(5, 0.05)]
    public void Piasters_to_pounds_is_exact(long piasters, decimal pounds)
        => Assert.Equal(pounds, ElectroCoGatewayV2.FromPiasters(piasters));

    [Fact]
    public void The_selector_defaults_to_v1_and_switches_to_v2_by_configuration()
    {
        var http = new HttpClient(new StubHandler(_ => Json("{}")));

        Assert.IsType<ElectroCoGateway>(ElectroCoGatewaySelector.Create(null, http, BaseUrl, SigningKey));
        Assert.IsType<ElectroCoGateway>(ElectroCoGatewaySelector.Create("v1", http, BaseUrl, SigningKey));
        Assert.IsType<ElectroCoGatewayV2>(ElectroCoGatewaySelector.Create("v2", http, BaseUrl, SigningKey));
        Assert.IsType<ElectroCoGatewayV2>(ElectroCoGatewaySelector.Create("V2", http, BaseUrl, SigningKey));
    }

    [Fact]
    public async Task V1_still_speaks_the_old_format_and_path()
    {
        // Guards the change request's other half: nothing outside the ElectroCo adapter moved.
        var handler = new StubHandler(_ => Json(
            "{\"account\":\"123\",\"customerName\":\"Ahmed Ashraf\",\"amount\":100.00," +
            "\"alreadyPaid\":false,\"status\":\"outstanding\",\"reason\":null}"));
        var gateway = new ElectroCoGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("123");

        Assert.Equal(100.00m, bill.Amount);
        Assert.Equal("/electroco/inquiry", handler.Requests[0].RequestUri!.AbsolutePath);
        Assert.Equal("?account=123", handler.Requests[0].RequestUri!.Query);
        Assert.False(handler.Requests[0].Headers.Contains(ElectroCoGatewayV2.SignatureHeader));
    }

    private static HttpResponseMessage Json(string json)
        => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken));

            return respond(request);
        }
    }
}
