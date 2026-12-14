using System.Net;
using System.Text;

using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Infrastructure.Billers.ElectroCo;

using Xunit;

namespace PayLink.UnitTests.Billers;

public class ElectroCoV1AdapterTests
{
    private static readonly IReadOnlyDictionary<string, string> Meter =
        new Dictionary<string, string> { ["meterNumber"] = "123456" };

    private static ElectroCoV1Adapter Create(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> h,
        int timeoutMs = 10_000) =>
        new(new HttpClient(new FakeHandler(h)) { BaseAddress = new Uri("http://electroco") },
            TimeSpan.FromMilliseconds(timeoutMs));

    private static Task<HttpResponseMessage> Json(HttpStatusCode code, string json) =>
        Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    private static BillerPaymentRequest PayReq() => new("PL-001", 1, Meter, Money.Egp(250m), "EC-123456");

    [Fact]
    public async Task Inquire_ValidMeter_ReturnsFoundWithAmount()
    {
        var a = Create((r, _) => Json(HttpStatusCode.OK, """{"meterNumber":"123456","amountDue":250.50,"billRef":"EC-123456"}"""));
        var res = await a.InquireAsync(new InquiryRequest(1, Meter));
        Assert.Equal(InquiryStatus.Found, res.Status);
        Assert.Equal(Money.Egp(250.50m), res.BillAmount);
        Assert.Equal("EC-123456", res.BillerReference);
    }

    [Fact]
    public async Task Inquire_UnknownMeter_ReturnsBillNotFound()
    {
        var a = Create((r, _) => Json(HttpStatusCode.NotFound, """{"errorCode":"EC-404"}"""));
        var res = await a.InquireAsync(new InquiryRequest(1, Meter));
        Assert.Equal(InquiryStatus.BillNotFound, res.Status);
    }

    [Fact]
    public async Task Inquire_BillerDown_ReturnsUnavailable()
    {
        var a = Create((r, _) => Json(HttpStatusCode.ServiceUnavailable, ""));
        Assert.Equal(InquiryStatus.Unavailable, (await a.InquireAsync(new InquiryRequest(1, Meter))).Status);
    }

    [Fact]
    public async Task Pay_Accepted_ReturnsPaidAndSendsReference()
    {
        string? body = null;
        var a = Create(async (r, _) =>
        {
            body = await r.Content!.ReadAsStringAsync();
            return await Json(HttpStatusCode.OK, """{"reference":"PL-001","status":"PAID","transactionId":"EC-TX-1"}""");
        });
        var res = await a.PayAsync(PayReq());
        Assert.Equal(BillerPaymentStatus.Paid, res.Status);
        Assert.Equal("EC-TX-1", res.BillerTransactionRef);
        Assert.Contains("PL-001", body);
    }

    [Theory]
    [InlineData("EC-402", BillerRefusalReason.BillerRejected)]
    [InlineData("EC-404", BillerRefusalReason.InvalidAccount)]
    [InlineData("EC-999", BillerRefusalReason.Other)]
    public async Task Pay_Refused_MapsReasonAndKeepsRawCode(string code, BillerRefusalReason expected)
    {
        var a = Create((r, _) => Json(HttpStatusCode.OK, $$"""{"reference":"PL-001","status":"REFUSED","errorCode":"{{code}}"}"""));
        var res = await a.PayAsync(PayReq());
        Assert.Equal(BillerPaymentStatus.Refused, res.Status);
        Assert.Equal(expected, res.Reason);
        Assert.Equal(code, res.RawCode);
    }

    [Fact] // hard case #2
    public async Task Pay_NoAnswerInTime_ReturnsTimedOut_NotException()
    {
        var a = Create(async (r, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }, timeoutMs: 100);
        var res = await a.PayAsync(PayReq());
        Assert.Equal(BillerPaymentStatus.TimedOut, res.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Pay_ServerError_ReturnsTimedOut_NeverFailed(HttpStatusCode code)
    {
        var a = Create((r, _) => Json(code, ""));
        Assert.Equal(BillerPaymentStatus.TimedOut, (await a.PayAsync(PayReq())).Status);
    }

    [Fact]
    public async Task Pay_ConnectionDrops_ReturnsTimedOut()
    {
        var a = Create((r, _) => throw new HttpRequestException("connection reset"));
        Assert.Equal(BillerPaymentStatus.TimedOut, (await a.PayAsync(PayReq())).Status);
    }

    [Fact]
    public async Task Pay_CallerCancels_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var a = Create(async (r, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; });
        var task = a.PayAsync(PayReq(), cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Theory]
    [InlineData("""{"status":"PAID"}""", HttpStatusCode.OK, BillerStatusKind.Paid)]
    [InlineData("""{"status":"REFUSED","errorCode":"EC-402"}""", HttpStatusCode.OK, BillerStatusKind.Refused)]
    [InlineData("""{"status":"NOT_FOUND"}""", HttpStatusCode.NotFound, BillerStatusKind.NotFound)]
    [InlineData("", HttpStatusCode.ServiceUnavailable, BillerStatusKind.Unavailable)]
    public async Task QueryStatus_MapsBillerAnswer(string json, HttpStatusCode code, BillerStatusKind expected)
    {
        var a = Create((r, _) => Json(code, json));
        Assert.Equal(expected, (await a.QueryStatusAsync("PL-001")).Status);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => f(r, ct);
    }
}