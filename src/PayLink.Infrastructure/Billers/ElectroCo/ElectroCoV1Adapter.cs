using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using PayLink.Application.Billers;
using PayLink.Domain.Common;

namespace PayLink.Infrastructure.Billers.ElectroCo;

public sealed class ElectroCoV1Adapter(HttpClient http, TimeSpan timeout) : IBillerAdapter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ElectroCo v1 wire format: private to this folder, nothing outside sees it.
    private sealed record BillDto(decimal AmountDue, string? BillRef);
    private sealed record PayRequestDto(string Reference, string MeterNumber, decimal Amount);
    private sealed record PayResponseDto(string? Status, string? TransactionId, string? ErrorCode);

    public async Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default)
    {
        var meter = Meter(request.Inputs);
        var res = await SendAsync(t => http.GetAsync($"/electroco/v1/bills/{Uri.EscapeDataString(meter)}", t), ct);

        if (res is null || (int)res.Value.Status >= 500) return Inquiry(InquiryStatus.Unavailable);
        if (res.Value.Status == HttpStatusCode.NotFound) return Inquiry(InquiryStatus.BillNotFound);

        var bill = Parse<BillDto>(res.Value.Body);
        if (res.Value.Status != HttpStatusCode.OK || bill is null) return Inquiry(InquiryStatus.Unavailable);
        return bill.AmountDue > 0
            ? new InquiryResult(InquiryStatus.Found, Money.Egp(bill.AmountDue), bill.BillRef)
            : Inquiry(InquiryStatus.NothingDue);
    }

    public async Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default)
    {
        var dto = new PayRequestDto(request.PaymentReference, Meter(request.Inputs), request.BillAmount.Amount);
        var res = await SendAsync(t => http.PostAsJsonAsync("/electroco/v1/payments", dto, Json, t), ct);

        // Anything unclear after the request may have been sent => TimedOut (payment becomes Unknown).
        var body = res is { Status: HttpStatusCode.OK } ? Parse<PayResponseDto>(res.Value.Body) : null;
        return body?.Status switch
        {
            "PAID" => new(BillerPaymentStatus.Paid, body.TransactionId, null, null),
            "REFUSED" => new(BillerPaymentStatus.Refused, null, MapReason(body.ErrorCode), body.ErrorCode),
            _ => new(BillerPaymentStatus.TimedOut, null, null, null)
        };
    }

    public async Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default)
    {
        var res = await SendAsync(t => http.GetAsync($"/electroco/v1/payments/{Uri.EscapeDataString(paymentReference)}", t), ct);
        if (res is null) return new(BillerStatusKind.Unavailable, null, null);
        if (res.Value.Status == HttpStatusCode.NotFound) return new(BillerStatusKind.NotFound, null, null);

        var body = res.Value.Status == HttpStatusCode.OK ? Parse<PayResponseDto>(res.Value.Body) : null;
        return body?.Status switch
        {
            "PAID" => new(BillerStatusKind.Paid, null, null),
            "REFUSED" => new(BillerStatusKind.Refused, MapReason(body.ErrorCode), body.ErrorCode),
            _ => new(BillerStatusKind.Unavailable, null, null)
        };
    }

    // Returns null on timeout or network error; rethrows only if the CALLER cancelled.
    private async Task<(HttpStatusCode Status, string Body)?> SendAsync(
        Func<CancellationToken, Task<HttpResponseMessage>> call, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var response = await call(cts.Token);
            return (response.StatusCode, await response.Content.ReadAsStringAsync(cts.Token));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (HttpRequestException) { return null; }
    }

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
        "EC-404" => BillerRefusalReason.InvalidAccount,
        "EC-402" => BillerRefusalReason.BillerRejected,
        _ => BillerRefusalReason.Other
    };
}