using System.Globalization;
using System.Net;
using System.Text;

using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Infrastructure.Billers.TopUpNet;

using Xunit;

namespace PayLink.UnitTests.Billers;

public class TopUpNetAdapterTests
{
    private const string CallbackUrl = "http://localhost:5216/api/callbacks/topupnet";

    private static readonly IReadOnlyDictionary<string, string> Phone =
        new Dictionary<string, string> { ["phoneNumber"] = "01012345678" };

    private static TopUpNetAdapter Create(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> h,
        int timeoutMs = 10_000,
        string callbackUrl = CallbackUrl) =>
        new(new HttpClient(new FakeHandler(h)) { BaseAddress = new Uri("http://topupnet") },
            TimeSpan.FromMilliseconds(timeoutMs),
            callbackUrl);

    private static Task<HttpResponseMessage> Json(HttpStatusCode code, string json) =>
        Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    private static BillerPaymentRequest PayReq(string reference = "PL-TOP-001", decimal amount = 50.25m, IReadOnlyDictionary<string, string>? inputs = null) =>
        new(reference, 3, inputs ?? Phone, Money.Egp(amount), null);

    [Fact]
    public async Task Inquire_TopUpHasNoInquiry_ReturnsUnavailableWithoutCallingBiller()
    {
        var called = false;
        var a = Create((_, _) =>
        {
            called = true;
            return Json(HttpStatusCode.OK, "{}");
        });

        var res = await a.InquireAsync(new InquiryRequest(3, Phone));

        Assert.False(called);
        Assert.Equal(InquiryStatus.Unavailable, res.Status);
        Assert.Equal(Money.Zero, res.BillAmount);
        Assert.Null(res.BillerReference);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Pay_MissingOrBlankPhoneNumber_ThrowsArgumentException(string? phone)
    {
        var inputs = phone is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string> { ["phoneNumber"] = phone };
        var a = Create((_, _) => Json(HttpStatusCode.Accepted, "{}"));

        await Assert.ThrowsAsync<ArgumentException>(() => a.PayAsync(PayReq(inputs: inputs)));
    }

    [Fact]
    public async Task Pay_Accepted_ReturnsPendingAndSendsExpectedPayload()
    {
        HttpMethod? method = null;
        string? path = null;
        string? body = null;
        var a = Create(async (r, _) =>
        {
            method = r.Method;
            path = r.RequestUri?.AbsolutePath;
            body = await r.Content!.ReadAsStringAsync();
            return await Json(HttpStatusCode.Accepted, """{"reference":"PL-TOP-001","status":"ACCEPTED"}""");
        });

        var res = await a.PayAsync(PayReq("PL-TOP-001", 50.25m));

        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/topupnet/topups", path);
        Assert.Equal(BillerPaymentStatus.Pending, res.Status);
        Assert.Null(res.BillerTransactionRef);
        Assert.Null(res.Reason);
        Assert.Null(res.RawCode);
        Assert.NotNull(body);
        Assert.Contains("\"reference\":\"PL-TOP-001\"", body);
        Assert.Contains("\"phoneNumber\":\"01012345678\"", body);
        Assert.Contains("\"amount\":50.25", body);
        Assert.Contains($"\"callbackUrl\":\"{CallbackUrl}\"", body);
    }

    [Fact]
    public async Task Pay_FormatsAmountWithInvariantCulture()
    {
        string? body = null;
        var a = Create(async (r, _) =>
        {
            body = await r.Content!.ReadAsStringAsync();
            return await Json(HttpStatusCode.Accepted, """{"reference":"PL-CULTURE-1","status":"ACCEPTED"}""");
        });

        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await a.PayAsync(PayReq("PL-CULTURE-1", 125.50m));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }

        Assert.NotNull(body);
        Assert.Contains("\"amount\":125.50", body);
    }

    [Fact]
    public async Task Pay_SameReferenceTwice_SendsSameReferenceAndReturnsPending()
    {
        var bodies = new List<string>();
        var a = Create(async (r, _) =>
        {
            bodies.Add(await r.Content!.ReadAsStringAsync());
            return await Json(HttpStatusCode.Accepted, """{"reference":"PL-IDEMP-1","status":"ACCEPTED"}""");
        });

        var req = PayReq("PL-IDEMP-1", 75.00m);
        var first = await a.PayAsync(req);
        var second = await a.PayAsync(req);

        Assert.Equal(2, bodies.Count);
        Assert.Contains("\"reference\":\"PL-IDEMP-1\"", bodies[0]);
        Assert.Contains("\"reference\":\"PL-IDEMP-1\"", bodies[1]);
        Assert.Equal(BillerPaymentStatus.Pending, first.Status);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Pay_SlowButValidWithinTimeout_ReturnsPending()
    {
        var a = Create(async (_, ct) =>
        {
            await Task.Delay(40, ct);
            return await Json(HttpStatusCode.Accepted, """{"reference":"PL-TOP-001","status":"ACCEPTED"}""");
        }, timeoutMs: 250);

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.Pending, res.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"status":"failed","reason":"TN-INVALID-PHONE"}""", BillerRefusalReason.InvalidAccount, "TN-INVALID-PHONE")]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"status":"refused","reason":"TN-REJECTED"}""", BillerRefusalReason.BillerRejected, "TN-REJECTED")]
    [InlineData(HttpStatusCode.BadRequest, """{"status":"failed","reason":"TN-999"}""", BillerRefusalReason.Other, "TN-999")]
    [InlineData(HttpStatusCode.BadRequest, "", BillerRefusalReason.Other, null)]
    public async Task Pay_Other4xx_MapsRefusedAndKeepsRawCode(
        HttpStatusCode code, string json, BillerRefusalReason expectedReason, string? expectedRawCode)
    {
        var a = Create((_, _) => Json(code, json));

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.Refused, res.Status);
        Assert.Equal(expectedReason, res.Reason);
        Assert.Equal(expectedRawCode, res.RawCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Pay_TransientOrServerError_ReturnsTimedOut(HttpStatusCode code)
    {
        var a = Create((_, _) => Json(code, ""));

        var res = await a.PayAsync(PayReq());

        Assert.Equal(BillerPaymentStatus.TimedOut, res.Status);
    }

    [Fact]
    public async Task Pay_NoAnswerInTime_ReturnsTimedOut_NotException()
    {
        var a = Create(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }, timeoutMs: 50);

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
    [InlineData("")]
    [InlineData("{not-json")]
    [InlineData("""{"reference":"PL-TOP-001","status":"UNKNOWN"}""")]
    public async Task Pay_MalformedOrUnexpectedAcceptedBody_ReturnsTimedOut(string json)
    {
        var a = Create((_, _) => Json(HttpStatusCode.Accepted, json));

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

    [Theory]
    [InlineData("""{"reference":"PL-TOP-001","status":"success"}""", HttpStatusCode.OK, BillerStatusKind.Paid)]
    [InlineData("""{"reference":"PL-TOP-001","status":"failed"}""", HttpStatusCode.OK, BillerStatusKind.Refused)]
    [InlineData("""{"reference":"PL-TOP-001","status":"pending"}""", HttpStatusCode.OK, BillerStatusKind.StillPending)]
    [InlineData("""{"status":"NOT_FOUND","reference":"PL-TOP-001"}""", HttpStatusCode.NotFound, BillerStatusKind.NotFound)]
    [InlineData("", HttpStatusCode.ServiceUnavailable, BillerStatusKind.Unavailable)]
    [InlineData("{not-json", HttpStatusCode.OK, BillerStatusKind.Unavailable)]
    public async Task QueryStatus_MapsBillerAnswer(string json, HttpStatusCode code, BillerStatusKind expected)
    {
        string? path = null;
        var a = Create((r, _) =>
        {
            path = r.RequestUri?.AbsolutePath;
            return Json(code, json);
        });

        var res = await a.QueryStatusAsync("PL-TOP-001");

        Assert.Equal("/topupnet/topups/PL-TOP-001", path);
        Assert.Equal(expected, res.Status);
    }

    [Fact]
    public async Task QueryStatus_Failed_SetsBillerRejectedReason()
    {
        var a = Create((_, _) => Json(HttpStatusCode.OK, """{"reference":"PL-TOP-001","status":"failed"}"""));

        var res = await a.QueryStatusAsync("PL-TOP-001");

        Assert.Equal(BillerStatusKind.Refused, res.Status);
        Assert.Equal(BillerRefusalReason.BillerRejected, res.Reason);
    }

    [Fact]
    public async Task QueryStatus_TimeoutOrConnectionDrop_ReturnsUnavailable()
    {
        var timedOut = Create(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }, timeoutMs: 50);
        var dropped = Create((_, _) => throw new HttpRequestException("connection reset"));

        Assert.Equal(BillerStatusKind.Unavailable, (await timedOut.QueryStatusAsync("PL-TOP-001")).Status);
        Assert.Equal(BillerStatusKind.Unavailable, (await dropped.QueryStatusAsync("PL-TOP-001")).Status);
    }

    [Fact]
    public async Task QueryStatus_CallerCancels_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var a = Create(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; });

        var task = a.QueryStatusAsync("PL-TOP-001", cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => f(r, ct);
    }
}
