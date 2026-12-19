// SPEC: US-15 (FR-15) - four billers, four protocols, and the protocol translation lives only in the adapter.
// Covers: each gateway's inquiry and pay translation, a refused account on every protocol, a reordered
// CSV header, and a slow biller surfacing as a cancellation (US-13 -> payment Unknown).
// Boundaries: the HTTP failure paths (non-2xx, timeout) are not translated into a BillPaymentResult;
// they throw, and PaymentService is what turns that into an Unknown payment with the funds held.
using System.Net;
using System.Text;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Billers.Gateways;

namespace PayLink.Tests.Billers;

public class BillerGatewayAdapterTests
{
    private const string BaseUrl = "http://biller.test";

    [Fact]
    public async Task ElectroCo_inquiry_reads_the_json_bill()
    {
        var handler = new StubHandler(_ => Respond(
            "{\"account\":\"123\",\"customerName\":\"Ahmed Ashraf\",\"amount\":100.00," +
            "\"alreadyPaid\":false,\"status\":\"outstanding\",\"reason\":null}",
            "application/json"));
        var gateway = new ElectroCoGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("123");

        Assert.Equal(BillerCodes.ElectroCo, bill.BillerId);
        Assert.Equal("123", bill.AccountNumber);
        Assert.Equal(100m, bill.Amount);
        Assert.Equal("Ahmed Ashraf", bill.CustomerName);
        Assert.False(bill.AlreadyPaid);
        Assert.Equal("/electroco/inquiry", handler.Requests[0].RequestUri!.AbsolutePath);
        Assert.Equal("?account=123", handler.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task ElectroCo_pay_sends_json_and_maps_the_json_receipt()
    {
        var handler = new StubHandler(_ => Respond(
            """{ "success": true, "billerReference": "ELC-ref1", "reason": null }""",
            "application/json"));
        var gateway = new ElectroCoGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("123", 100m, "ref1");

        Assert.True(result.Success);
        Assert.Equal("ELC-ref1", result.BillerReference);
        Assert.Null(result.FailureReason);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Contains("\"reference\":\"ref1\"", handler.Bodies[0]);
    }

    [Fact]
    public async Task ElectroCo_pay_maps_a_refusal_into_a_failed_result()
    {
        var handler = new StubHandler(_ => Respond(
            """{ "success": false, "billerReference": null, "reason": "The account is blocked at the biller." }""",
            "application/json"));
        var gateway = new ElectroCoGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("9001", 100m, "ref2");

        Assert.False(result.Success);
        Assert.Null(result.BillerReference);
        Assert.Equal("The account is blocked at the biller.", result.FailureReason);
    }

    [Fact]
    public async Task ElectroCo_inquiry_throws_for_a_refused_account()
    {
        var handler = new StubHandler(_ => Respond(
            "{\"account\":\"9001\",\"amount\":100.00,\"alreadyPaid\":false," +
            "\"status\":\"refused\",\"reason\":\"The account is blocked at the biller.\"}",
            "application/json"));
        var gateway = new ElectroCoGateway(new HttpClient(handler), BaseUrl);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => gateway.InquiryAsync("9001"));

        Assert.Contains("refused", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AquaCo_inquiry_reads_the_xml_bill()
    {
        var handler = new StubHandler(_ => Respond(
            """
            <BillInquiry>
              <Account>555</Account>
              <Customer>Aqua Customer</Customer>
              <Amount>150.00</Amount>
              <AlreadyPaid>false</AlreadyPaid>
              <Status>outstanding</Status>
            </BillInquiry>
            """,
            "application/xml"));
        var gateway = new AquaCoGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("555");

        Assert.Equal(BillerCodes.AquaCo, bill.BillerId);
        Assert.Equal("555", bill.AccountNumber);
        Assert.Equal(150m, bill.Amount);
        Assert.Equal("Aqua Customer", bill.CustomerName);
        Assert.False(bill.AlreadyPaid);
        Assert.Equal("/aquaco/inquiry", handler.Requests[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task AquaCo_pay_sends_an_xml_request_and_reads_the_xml_receipt()
    {
        var handler = new StubHandler(_ => Respond(
            "<BillPayment><Success>true</Success><Reference>AQC-ref3</Reference><Reason></Reason></BillPayment>",
            "application/xml"));
        var gateway = new AquaCoGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("555", 150m, "ref3");

        Assert.True(result.Success);
        Assert.Equal("AQC-ref3", result.BillerReference);
        Assert.Null(result.FailureReason);
        Assert.Contains("<Account>555</Account>", handler.Bodies[0]);
        Assert.Contains("<Amount>150.00</Amount>", handler.Bodies[0]);
        Assert.Contains("<Reference>ref3</Reference>", handler.Bodies[0]);
    }

    [Fact]
    public async Task AquaCo_pay_maps_a_refusal_into_a_failed_result()
    {
        var handler = new StubHandler(_ => Respond(
            "<BillPayment><Success>false</Success><Reference></Reference><Reason>The account is blocked at the biller.</Reason></BillPayment>",
            "application/xml"));
        var gateway = new AquaCoGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("9002", 150m, "ref4");

        Assert.False(result.Success);
        Assert.Null(result.BillerReference);
        Assert.Equal("The account is blocked at the biller.", result.FailureReason);
    }

    [Fact]
    public async Task TopUpNet_inquiry_reads_the_pipe_delimited_line()
    {
        var handler = new StubHandler(_ => Respond("topupnet|01000000000|75.00|0"));
        var gateway = new TopUpNetGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("01000000000");

        Assert.Equal(BillerCodes.TopUpNet, bill.BillerId);
        Assert.Equal("01000000000", bill.AccountNumber);
        Assert.Equal(75m, bill.Amount);
        Assert.Null(bill.CustomerName);
        Assert.False(bill.AlreadyPaid);
        Assert.Equal("/topupnet/inquiry", handler.Requests[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task TopUpNet_inquiry_reports_an_already_paid_account()
    {
        var handler = new StubHandler(_ => Respond("topupnet|000123|75.00|1"));
        var gateway = new TopUpNetGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("000123");

        Assert.True(bill.AlreadyPaid);
    }

    [Fact]
    public async Task TopUpNet_pay_sends_a_pipe_line_and_reads_the_OK_answer()
    {
        var handler = new StubHandler(_ => Respond("topupnet|01000000000|OK|TOP-ref5"));
        var gateway = new TopUpNetGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("01000000000", 75m, "ref5");

        Assert.True(result.Success);
        Assert.Equal("TOP-ref5", result.BillerReference);
        Assert.Equal("01000000000|75.00|ref5", handler.Bodies[0]);
    }

    [Fact]
    public async Task TopUpNet_pay_maps_a_FAIL_line_into_a_failed_result()
    {
        var handler = new StubHandler(_ => Respond("topupnet|9003|FAIL|The account is blocked at the biller."));
        var gateway = new TopUpNetGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("9003", 75m, "ref6");

        Assert.False(result.Success);
        Assert.Null(result.BillerReference);
        Assert.Equal("The account is blocked at the biller.", result.FailureReason);
    }

    [Fact]
    public async Task NetCo_inquiry_reads_the_csv_row_by_header_name()
    {
        var handler = new StubHandler(_ => Respond(
            "account,customer,amount,status\r\n777,NetCo Subscriber,200.00,outstanding\r\n",
            "text/csv"));
        var gateway = new NetCoGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("777");

        Assert.Equal(BillerCodes.NetCo, bill.BillerId);
        Assert.Equal("777", bill.AccountNumber);
        Assert.Equal(200m, bill.Amount);
        Assert.Equal("NetCo Subscriber", bill.CustomerName);
        Assert.False(bill.AlreadyPaid);
    }

    [Fact]
    public async Task NetCo_inquiry_still_works_when_the_columns_are_reordered()
    {
        var handler = new StubHandler(_ => Respond(
            "status,amount,customer,account\r\noutstanding,200.00,NetCo Subscriber,777\r\n",
            "text/csv"));
        var gateway = new NetCoGateway(new HttpClient(handler), BaseUrl);

        var bill = await gateway.InquiryAsync("777");

        Assert.Equal("777", bill.AccountNumber);
        Assert.Equal(200m, bill.Amount);
        Assert.Equal("NetCo Subscriber", bill.CustomerName);
    }

    [Fact]
    public async Task NetCo_pay_reads_the_csv_receipt_by_header_name()
    {
        var handler = new StubHandler(_ => Respond(
            "success,reference,reason,account\r\ntrue,NET-ref7,,777\r\n",
            "text/csv"));
        var gateway = new NetCoGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("777", 200m, "ref7");

        Assert.True(result.Success);
        Assert.Equal("NET-ref7", result.BillerReference);
        Assert.Null(result.FailureReason);
        Assert.Equal("777,200.00,ref7", handler.Bodies[0]);
    }

    [Fact]
    public async Task NetCo_pay_maps_a_refusal_into_a_failed_result()
    {
        var handler = new StubHandler(_ => Respond(
            "account,success,reference,reason\r\n9004,false,,The account is blocked at the biller.\r\n",
            "text/csv"));
        var gateway = new NetCoGateway(new HttpClient(handler), BaseUrl);

        var result = await gateway.PayAsync("9004", 200m, "ref8");

        Assert.False(result.Success);
        Assert.Null(result.BillerReference);
        Assert.Equal("The account is blocked at the biller.", result.FailureReason);
    }

    [Fact]
    public async Task A_biller_that_is_too_slow_surfaces_a_cancellation()
    {
        // PaymentService catches this and marks the payment Unknown (US-13); it is never a silent success.
        using var http = new HttpClient(new SlowHandler(TimeSpan.FromSeconds(5)))
        {
            Timeout = TimeSpan.FromMilliseconds(50)
        };
        var gateway = new ElectroCoGateway(http, BaseUrl);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gateway.PayAsync("123", 100m, "ref9"));
    }

    [Fact]
    public void The_factory_resolves_every_gateway_by_its_biller_code()
    {
        var http = new HttpClient(new StubHandler(_ => Respond("unused")));
        var factory = new BillerGatewayFactory(new IBillerGateway[]
        {
            new ElectroCoGateway(http, BaseUrl),
            new AquaCoGateway(http, BaseUrl),
            new TopUpNetGateway(http, BaseUrl),
            new NetCoGateway(http, BaseUrl)
        });

        foreach (var code in BillerCodes.All)
            Assert.Equal(code, factory.Get(code).BillerId);
    }

    private static HttpResponseMessage Respond(string body, string contentType = "text/plain")
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, contentType) };

    /// <summary>Answers every request with one canned response and records what was sent.</summary>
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

    /// <summary>A biller that never answers in time.</summary>
    private sealed class SlowHandler(TimeSpan delay) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
