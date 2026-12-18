using System.Net;
using System.Text;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Infrastructure.Billers;
using PayLink.Infrastructure.Billers.ElectroCo;

using Xunit;

namespace PayLink.UnitTests.Billers;

public class ElectroCoV2AdapterTests
{
    private const string Secret = "test-secret";
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyDictionary<string, string> Meter =
        new Dictionary<string, string> { ["meterNumber"] = "123456" };

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => f(r, ct);
    }

    private static ElectroCoV2Adapter Create(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> h, int timeoutMs = 10_000) =>
        new(new HttpClient(new FakeHandler(h)) { BaseAddress = new Uri("http://electroco") },
            TimeSpan.FromMilliseconds(timeoutMs), Secret, new FixedClock(Now));

    private static Task<HttpResponseMessage> Json(HttpStatusCode code, string json) =>
        Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    private static BillerPaymentRequest PayReq() => new("PL-001", 1, Meter, Money.Egp(250m), "EC2-123456");

    [Fact]
    public async Task Inquire_ConvertsPiastersToPounds()
    {
        var a = Create((r, _) => Json(HttpStatusCode.OK, """{"meterNo":"123456","amountPiasters":25050,"billId":"EC2-123456"}"""));
        var res = await a.InquireAsync(new InquiryRequest(1, Meter));
        Assert.Equal(InquiryStatus.Found, res.Status);
        Assert.Equal(Money.Egp(250.50m), res.BillAmount);
        Assert.Equal("EC2-123456", res.BillerReference);
    }

    [Fact]
    public async Task Inquire_UnknownMeter_ReturnsBillNotFound()
    {
        var a = Create((r, _) => Json(HttpStatusCode.NotFound, """{"code":"E2-404"}"""));
        Assert.Equal(InquiryStatus.BillNotFound, (await a.InquireAsync(new InquiryRequest(1, Meter))).Status);
    }

    [Fact]
    public async Task Pay_SendsPiastersKeyAndValidSignature()
    {
        string? body = null, ts = null, sig = null; string? path = null;
        var a = Create(async (r, _) =>
        {
            body = await r.Content!.ReadAsStringAsync();
            ts = r.Headers.GetValues("X-Timestamp").Single();
            sig = r.Headers.GetValues("X-Signature").Single();
            path = r.RequestUri!.AbsolutePath;
            return await Json(HttpStatusCode.OK, """{"idempotencyKey":"PL-001","state":"SETTLED","txnId":"EC2-TX-1"}""");
        });

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.Paid, res.Status);
        Assert.Equal("EC2-TX-1", res.BillerTransactionRef);
        Assert.Contains("\"amountPiasters\":25000", body);
        Assert.Contains("\"idempotencyKey\":\"PL-001\"", body);
        Assert.Equal(Now.ToUnixTimeSeconds().ToString(), ts);
        Assert.Equal(new ElectroCoV2Signer(Secret).Sign("POST", path!, ts!, body!), sig);
    }

    [Theory]
    [InlineData("E2-402", BillerRefusalReason.BillerRejected)]
    [InlineData("E2-404", BillerRefusalReason.InvalidAccount)]
    [InlineData("E2-999", BillerRefusalReason.Other)]
    public async Task Pay_Declined_MapsReasonAndKeepsRawCode(string code, BillerRefusalReason expected)
    {
        var a = Create((r, _) => Json(HttpStatusCode.OK, $$"""{"idempotencyKey":"PL-001","state":"DECLINED","code":"{{code}}"}"""));
        var res = await a.PayAsync(PayReq());
        Assert.Equal(BillerPaymentStatus.Refused, res.Status);
        Assert.Equal(expected, res.Reason);
        Assert.Equal(code, res.RawCode);
    }

    [Fact]
    public async Task Pay_Unauthorized_IsRefused_NotUnknown()
    {
        var a = Create((r, _) => Json(HttpStatusCode.Unauthorized, """{"code":"E2-401"}"""));
        var res = await a.PayAsync(PayReq());
        Assert.Equal(BillerPaymentStatus.Refused, res.Status);
        Assert.Equal("E2-401", res.RawCode);
    }

    [Fact]
    public async Task Pay_NoAnswerInTime_ReturnsTimedOut()
    {
        var a = Create(async (r, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }, timeoutMs: 100);
        Assert.Equal(BillerPaymentStatus.TimedOut, (await a.PayAsync(PayReq())).Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Pay_ServerError_ReturnsTimedOut(HttpStatusCode code)
    {
        var a = Create((r, _) => Json(code, ""));
        Assert.Equal(BillerPaymentStatus.TimedOut, (await a.PayAsync(PayReq())).Status);
    }

    [Theory]
    [InlineData("""{"state":"SETTLED"}""", HttpStatusCode.OK, BillerStatusKind.Paid)]
    [InlineData("""{"state":"DECLINED","code":"E2-402"}""", HttpStatusCode.OK, BillerStatusKind.Refused)]
    [InlineData("""{"state":"NOT_FOUND"}""", HttpStatusCode.NotFound, BillerStatusKind.NotFound)]
    [InlineData("", HttpStatusCode.ServiceUnavailable, BillerStatusKind.Unavailable)]
    public async Task QueryStatus_MapsBillerAnswer(string json, HttpStatusCode code, BillerStatusKind expected)
    {
        var a = Create((r, _) => Json(code, json));
        Assert.Equal(expected, (await a.QueryStatusAsync("PL-001")).Status);
    }

    [Theory]
    [InlineData("v1", typeof(ElectroCoV1Adapter))]
    [InlineData("v2", typeof(ElectroCoV2Adapter))]
    public void ApiVersionConfig_SelectsTheAdapter(string version, Type expected)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayLink:Billers:LiveBillerTimeoutSeconds"] = "10",
            ["PayLink:Billers:ElectroCo:BaseUrl"] = "http://e",
            ["PayLink:Billers:ElectroCo:ApiVersion"] = version,
            ["PayLink:Billers:ElectroCo:SigningSecret"] = "s",
            ["PayLink:Billers:AquaCo:BaseUrl"] = "http://a",
            ["PayLink:Billers:TopUpNet:BaseUrl"] = "http://t",
            ["PayLink:Billers:TopUpNet:CallbackUrl"] = "http://c"
        }).Build();

        var sp = new ServiceCollection().AddBillerAdapters(config).BuildServiceProvider();
        Assert.IsType(expected, sp.GetRequiredService<IBillerAdapterFactory>().GetAdapter("electroco"));
    }
}