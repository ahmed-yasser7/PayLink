using System.Net;
using System.Text;

using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Infrastructure.Billers.AquaCo;

using Xunit;

namespace PayLink.UnitTests.Billers;

public class AquaCoAdapterTests
{
    private static readonly IReadOnlyDictionary<string, string> Customer =
        new Dictionary<string, string> { ["customerCode"] = "2000001" };

    private static AquaCoAdapter Create(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> h,
        int timeoutMs = 10_000) =>
        new(new HttpClient(new FakeHandler(h)) { BaseAddress = new Uri("http://aquaco") },
            TimeSpan.FromMilliseconds(timeoutMs));

    private static Task<HttpResponseMessage> SoapReply(HttpStatusCode code, string operationXml)
    {
        string envelope =
            $"<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\"><soap:Body>{operationXml}</soap:Body></soap:Envelope>";
        return Task.FromResult(new HttpResponseMessage(code)
        {
            Content = new StringContent(envelope, Encoding.UTF8, "text/xml")
        });
    }

    private static Task<HttpResponseMessage> RawReply(HttpStatusCode code, string body) =>
        Task.FromResult(new HttpResponseMessage(code)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/xml")
        });

    private static BillerPaymentRequest PayReq(string reference = "PL-001", decimal amount = 120.75m) =>
        new(reference, 2, Customer, Money.Egp(amount), "AQ-2000001");

    [Fact]
    public async Task Inquire_ValidCustomer_ReturnsFoundWithAmountAndReference()
    {
        string? body = null;
        HttpMethod? method = null;
        string? path = null;
        var a = Create(async (r, _) =>
        {
            method = r.Method;
            path = r.RequestUri?.AbsolutePath;
            body = await r.Content!.ReadAsStringAsync();
            return await SoapReply(HttpStatusCode.OK,
                "<GetBillResponse><ResultCode>0</ResultCode><BillTotal>120.75</BillTotal><BillRef>AQ-2000001</BillRef></GetBillResponse>");
        });

        var res = await a.InquireAsync(new InquiryRequest(2, Customer));

        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/aquaco/soap", path);
        Assert.Contains("GetBillRequest", body);
        Assert.Contains("<CustomerCode>2000001</CustomerCode>", body);
        Assert.Equal(InquiryStatus.Found, res.Status);
        Assert.Equal(Money.Egp(120.75m), res.BillAmount);
        Assert.Equal("AQ-2000001", res.BillerReference);
    }

    [Fact]
    public async Task Inquire_ZeroAmount_ReturnsNothingDue()
    {
        var a = Create((_, _) => SoapReply(HttpStatusCode.OK,
            "<GetBillResponse><ResultCode>0</ResultCode><BillTotal>0.00</BillTotal><BillRef>AQ-2000001</BillRef></GetBillResponse>"));

        var res = await a.InquireAsync(new InquiryRequest(2, Customer));

        Assert.Equal(InquiryStatus.NothingDue, res.Status);
        Assert.Equal(Money.Zero, res.BillAmount);
    }

    [Fact]
    public async Task Inquire_UnknownCustomer_ReturnsBillNotFound()
    {
        var a = Create((_, _) => SoapReply(HttpStatusCode.OK,
            "<GetBillResponse><ResultCode>A-101</ResultCode><ResultMessage>Unknown customer</ResultMessage></GetBillResponse>"));

        var res = await a.InquireAsync(new InquiryRequest(2, Customer));

        Assert.Equal(InquiryStatus.BillNotFound, res.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, "<not-valid-xml")]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, "<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\"><soap:Body><Fault><FaultString>Malformed request</FaultString></Fault></soap:Body></soap:Envelope>")]
    public async Task Inquire_BillerDownOrInvalidXml_ReturnsUnavailable(HttpStatusCode code, string body)
    {
        var a = Create((_, _) => RawReply(code, body));

        var res = await a.InquireAsync(new InquiryRequest(2, Customer));

        Assert.Equal(InquiryStatus.Unavailable, res.Status);
    }

    [Fact]
    public async Task Inquire_DtdInXml_IsProhibitedAndReturnsUnavailable()
    {
        const string xmlWithDtd = """
            <?xml version="1.0"?>
            <!DOCTYPE foo [<!ENTITY xxe "120.75">]>
            <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
              <soap:Body>
                <GetBillResponse>
                  <ResultCode>0</ResultCode>
                  <BillTotal>&xxe;</BillTotal>
                  <BillRef>AQ-2000001</BillRef>
                </GetBillResponse>
              </soap:Body>
            </soap:Envelope>
            """;

        var a = Create((_, _) => RawReply(HttpStatusCode.OK, xmlWithDtd));

        var res = await a.InquireAsync(new InquiryRequest(2, Customer));

        Assert.Equal(InquiryStatus.Unavailable, res.Status);
    }

    [Fact]
    public async Task Pay_Accepted_ReturnsPaidAndSendsTxnIdUnchanged()
    {
        string? body = null;
        const string reference = "PL-REF-2026_01";
        var a = Create(async (r, _) =>
        {
            body = await r.Content!.ReadAsStringAsync();
            return await SoapReply(HttpStatusCode.OK,
                "<SubmitPaymentResponse><ResultCode>0</ResultCode><ReceiptNo>AQ-R-00001</ReceiptNo></SubmitPaymentResponse>");
        });

        var res = await a.PayAsync(PayReq(reference, 120.75m));

        Assert.Equal(BillerPaymentStatus.Paid, res.Status);
        Assert.Equal("AQ-R-00001", res.BillerTransactionRef);
        Assert.Contains("<SubmitPaymentRequest>", body);
        Assert.Contains("<CustomerCode>2000001</CustomerCode>", body);
        Assert.Contains("<PaymentAmount>120.75</PaymentAmount>", body);
        Assert.Contains($"<TxnId>{reference}</TxnId>", body);
    }

    [Fact]
    public async Task Pay_SameReferenceTwice_GivesSameResult()
    {
        var sentTxnIds = new List<string>();
        var a = Create(async (r, _) =>
        {
            var reqXml = await r.Content!.ReadAsStringAsync();
            sentTxnIds.Add(reqXml);
            return await SoapReply(HttpStatusCode.OK,
                "<SubmitPaymentResponse><ResultCode>0</ResultCode><ReceiptNo>AQ-R-SAME</ReceiptNo></SubmitPaymentResponse>");
        });

        var req = PayReq("PL-IDEMP-1", 120.75m);
        var first = await a.PayAsync(req);
        var second = await a.PayAsync(req);

        Assert.Equal(2, sentTxnIds.Count);
        Assert.Contains("<TxnId>PL-IDEMP-1</TxnId>", sentTxnIds[0]);
        Assert.Contains("<TxnId>PL-IDEMP-1</TxnId>", sentTxnIds[1]);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Pay_SlowButValidWithinTimeout_ReturnsPaid()
    {
        var a = Create(async (_, ct) =>
        {
            await Task.Delay(40, ct);
            return await SoapReply(HttpStatusCode.OK,
                "<SubmitPaymentResponse><ResultCode>0</ResultCode><ReceiptNo>AQ-R-SLOW</ReceiptNo></SubmitPaymentResponse>");
        }, timeoutMs: 250);

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.Paid, res.Status);
        Assert.Equal("AQ-R-SLOW", res.BillerTransactionRef);
    }

    [Theory]
    [InlineData("A-101", BillerRefusalReason.InvalidAccount)]
    [InlineData("A-207", BillerRefusalReason.AmountExceedsBill)]
    [InlineData("A-300", BillerRefusalReason.BillerRejected)]
    [InlineData("A-999", BillerRefusalReason.Other)]
    public async Task Pay_Refused_MapsReasonAndKeepsRawCode(string code, BillerRefusalReason expected)
    {
        var a = Create((_, _) => SoapReply(HttpStatusCode.OK,
            $"<SubmitPaymentResponse><ResultCode>{code}</ResultCode></SubmitPaymentResponse>"));

        var res = await a.PayAsync(PayReq(amount: 200.00m));

        Assert.Equal(BillerPaymentStatus.Refused, res.Status);
        Assert.Equal(expected, res.Reason);
        Assert.Equal(code, res.RawCode);
    }

    [Fact]
    public async Task Pay_NoAnswerInTime_ReturnsTimedOut_NotException()
    {
        var a = Create(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }, timeoutMs: 50);

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.TimedOut, res.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Pay_ServerError_ReturnsTimedOut_NeverRefused(HttpStatusCode code)
    {
        var a = Create((_, _) => RawReply(code, ""));

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.TimedOut, res.Status);
    }

    [Fact]
    public async Task Pay_ConnectionDrops_ReturnsTimedOut()
    {
        var a = Create((_, _) => throw new HttpRequestException("connection reset"));

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.TimedOut, res.Status);
    }

    [Theory]
    [InlineData("<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\"><soap:Body><Fault><FaultString>Malformed request</FaultString></Fault></soap:Body></soap:Envelope>")]
    [InlineData("<not-valid-xml")]
    [InlineData("")]
    public async Task Pay_FaultOrMalformedOrEmptyXml_ReturnsTimedOut(string body)
    {
        var a = Create((_, _) => RawReply(HttpStatusCode.OK, body));

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.TimedOut, res.Status);
    }

    [Fact]
    public async Task Pay_CallerCancels_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var a = Create(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; });

        var task = a.PayAsync(PayReq(), cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task QueryStatus_Paid_ReturnsPaid()
    {
        string? body = null;
        var a = Create(async (r, _) =>
        {
            body = await r.Content!.ReadAsStringAsync();
            return await SoapReply(HttpStatusCode.OK,
                "<PaymentStatusResponse><ResultCode>0</ResultCode><State>PAID</State></PaymentStatusResponse>");
        });

        var res = await a.QueryStatusAsync("PL-001");

        Assert.Contains("<PaymentStatusRequest>", body);
        Assert.Contains("<TxnId>PL-001</TxnId>", body);
        Assert.Equal(BillerStatusKind.Paid, res.Status);
    }

    [Fact]
    public async Task QueryStatus_Refused_ReturnsRefusedWithBillerRejected()
    {
        var a = Create((_, _) => SoapReply(HttpStatusCode.OK,
            "<PaymentStatusResponse><ResultCode>0</ResultCode><State>REFUSED</State></PaymentStatusResponse>"));

        var res = await a.QueryStatusAsync("PL-001");

        Assert.Equal(BillerStatusKind.Refused, res.Status);
        Assert.Equal(BillerRefusalReason.BillerRejected, res.Reason);
    }

    [Fact]
    public async Task QueryStatus_UnknownTransaction_ReturnsNotFound()
    {
        var a = Create((_, _) => SoapReply(HttpStatusCode.OK,
            "<PaymentStatusResponse><ResultCode>A-404</ResultCode></PaymentStatusResponse>"));

        var res = await a.QueryStatusAsync("PL-001");

        Assert.Equal(BillerStatusKind.NotFound, res.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, "<not-valid-xml")]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, "<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\"><soap:Body><Fault><FaultString>Bad</FaultString></Fault></soap:Body></soap:Envelope>")]
    public async Task QueryStatus_InvalidOrServerError_ReturnsUnavailable(HttpStatusCode code, string body)
    {
        var a = Create((_, _) => RawReply(code, body));

        var res = await a.QueryStatusAsync("PL-001");

        Assert.Equal(BillerStatusKind.Unavailable, res.Status);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => f(r, ct);
    }
}