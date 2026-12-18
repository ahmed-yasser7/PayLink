using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

using PayLink.Application.Billers;
using PayLink.Domain.Common;

namespace PayLink.Infrastructure.Billers.ElectroCo;

/// <summary>ElectroCo API v2: new field names, amounts in piasters, signed requests. Same IBillerAdapter contract as v1.</summary>
public sealed class ElectroCoV2Adapter(HttpClient http, TimeSpan timeout, string signingSecret, TimeProvider? clock = null) : IBillerAdapter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ElectroCoV2Signer _signer = new(signingSecret);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // v2 wire format: private to this folder.
    private sealed record BillDto(string? MeterNo, long AmountPiasters, string? BillId);
    private sealed record PayRequestDto(string IdempotencyKey, string MeterNo, long AmountPiasters);
    private sealed record TxnDto(string? State, string? TxnId, string? Code);

    public async Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default)
    {
        var meter = Meter(request.Inputs);
        var res = await SendAsync(HttpMethod.Get, $"/electroco/v2/customers/{Uri.EscapeDataString(meter)}/bill", null, ct);

        if (res is null || (int)res.Value.Status >= 500) return Inquiry(InquiryStatus.Unavailable);
        if (res.Value.Status == HttpStatusCode.NotFound) return Inquiry(InquiryStatus.BillNotFound);

        var bill = Parse<BillDto>(res.Value.Body);
        if (res.Value.Status != HttpStatusCode.OK || bill is null) return Inquiry(InquiryStatus.Unavailable);
        return bill.AmountPiasters > 0
            ? new InquiryResult(InquiryStatus.Found, Money.Egp(bill.AmountPiasters / 100m), bill.BillId)
            : Inquiry(InquiryStatus.NothingDue);
    }

    public async Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default)
    {
        var dto = new PayRequestDto(request.PaymentReference, Meter(request.Inputs), ToPiasters(request.BillAmount.Amount));
        var res = await SendAsync(HttpMethod.Post, "/electroco/v2/transactions", JsonSerializer.Serialize(dto, Json), ct);

        // 401 = our signature was rejected: the biller did not process it, so it is a refusal, not Unknown.
        if (res is { Status: HttpStatusCode.Unauthorized })
            return new(BillerPaymentStatus.Refused, null, BillerRefusalReason.BillerRejected, "E2-401");

        var body = res is { Status: HttpStatusCode.OK } ? Parse<TxnDto>(res.Value.Body) : null;
        return body?.State switch
        {
            "SETTLED" => new(BillerPaymentStatus.Paid, body.TxnId, null, null),
            "DECLINED" => new(BillerPaymentStatus.Refused, null, MapReason(body.Code), body.Code),
            _ => new(BillerPaymentStatus.TimedOut, null, null, null)
        };
    }

    public async Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default)
    {
        var res = await SendAsync(HttpMethod.Get, $"/electroco/v2/transactions/{Uri.EscapeDataString(paymentReference)}", null, ct);
        if (res is null) return new(BillerStatusKind.Unavailable, null, null);
        if (res.Value.Status == HttpStatusCode.NotFound) return new(BillerStatusKind.NotFound, null, null);

        var body = res.Value.Status == HttpStatusCode.OK ? Parse<TxnDto>(res.Value.Body) : null;
        return body?.State switch
        {
            "SETTLED" => new(BillerStatusKind.Paid, null, null),
            "DECLINED" => new(BillerStatusKind.Refused, MapReason(body.Code), body.Code),
            _ => new(BillerStatusKind.Unavailable, null, null)
        };
    }

    // Signs every request. Returns null on timeout or network error; rethrows only if the CALLER cancelled.
    private async Task<(HttpStatusCode Status, string Body)?> SendAsync(HttpMethod method, string path, string? body, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var req = new HttpRequestMessage(method, path);
            var ts = _clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            if (body is not null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            req.Headers.Add("X-Timestamp", ts);
            req.Headers.Add("X-Signature", _signer.Sign(method.Method, path, ts, body ?? ""));

            using var response = await http.SendAsync(req, cts.Token);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(cts.Token));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (HttpRequestException) { return null; }
    }

    private static long ToPiasters(decimal pounds) => (long)decimal.Round(pounds * 100m, 0, MidpointRounding.AwayFromZero);

    private static T? Parse<T>(string body) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(body, Json); }
        catch (JsonException) { return null; }
    }

    private static string Meter(IReadOnlyDictionary<string, string> inputs) =>
        inputs.TryGetValue("meterNumber", out var m) && !string.IsNullOrWhiteSpace(m)
            ? m : throw new ArgumentException("meterNumber is required for ElectroCo");

    private static InquiryResult Inquiry(InquiryStatus s) => new(s, Money.Egp(0m), null);

    private static BillerRefusalReason MapReason(string? code) => code switch
    {
        "E2-404" => BillerRefusalReason.InvalidAccount,
        "E2-402" => BillerRefusalReason.BillerRejected,
        _ => BillerRefusalReason.Other
    };
}