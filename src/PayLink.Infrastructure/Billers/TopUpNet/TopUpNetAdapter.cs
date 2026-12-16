using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using PayLink.Application.Billers;
using PayLink.Domain.Common;

namespace PayLink.Infrastructure.Billers.TopUpNet;

public sealed class TopUpNetAdapter(HttpClient http, TimeSpan timeout, string callbackUrl) : IBillerAdapter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // TopUpNet wire format: private to this folder, nothing outside sees it.
    private sealed record TopUpRequestDto(string Reference, string PhoneNumber, decimal Amount, string CallbackUrl);
    private sealed record TopUpResponseDto(string? Reference, string? Status, string? TransactionId, string? Reason, string? ErrorCode);
    private sealed record StatusResponseDto(string? Reference, string? Status, string? Reason, string? ErrorCode);

    public Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default) =>
        // TopUpNet is a mobile top-up biller and has no bill-inquiry endpoint.
        Task.FromResult(new InquiryResult(InquiryStatus.Unavailable, Money.Zero, null));

    public async Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default)
    {
        var dto = new TopUpRequestDto(
            request.PaymentReference,
            PhoneNumber(request.Inputs),
            request.BillAmount.Amount,
            callbackUrl);

        var res = await SendAsync(t => http.PostAsJsonAsync("/topupnet/topups", dto, Json, t), ct);
        if (res is null)
        {
            return TimedOut();
        }

        var statusCode = res.Value.Status;
        if ((int)statusCode >= 500 || statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
        {
            return TimedOut();
        }

        var body = Parse<TopUpResponseDto>(res.Value.Body);

        if ((int)statusCode is >= 400 and < 500)
        {
            var rawCode = body?.Reason ?? body?.ErrorCode;
            return new BillerPaymentResult(BillerPaymentStatus.Refused, null, MapReason(rawCode), rawCode);
        }

        if (statusCode is not (HttpStatusCode.Accepted or HttpStatusCode.OK) || body is null)
        {
            return TimedOut();
        }

        if (string.Equals(body.Status, "ACCEPTED", StringComparison.OrdinalIgnoreCase))
        {
            return new BillerPaymentResult(BillerPaymentStatus.Pending, null, null, null);
        }

        if (string.Equals(body.Status, "FAILED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(body.Status, "REFUSED", StringComparison.OrdinalIgnoreCase))
        {
            var rawCode = body.Reason ?? body.ErrorCode;
            return new BillerPaymentResult(BillerPaymentStatus.Refused, null, MapReason(rawCode), rawCode);
        }

        return TimedOut();
    }

    public async Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default)
    {
        var res = await SendAsync(t => http.GetAsync($"/topupnet/topups/{Uri.EscapeDataString(paymentReference)}", t), ct);
        if (res is null)
        {
            return new BillerStatusResult(BillerStatusKind.Unavailable, null, null);
        }

        if (res.Value.Status == HttpStatusCode.NotFound)
        {
            return new BillerStatusResult(BillerStatusKind.NotFound, null, null);
        }

        var body = res.Value.Status == HttpStatusCode.OK ? Parse<StatusResponseDto>(res.Value.Body) : null;
        if (body?.Status is null)
        {
            return new BillerStatusResult(BillerStatusKind.Unavailable, null, null);
        }

        return body.Status.ToLowerInvariant() switch
        {
            "success" => new BillerStatusResult(BillerStatusKind.Paid, null, null),
            "failed" => MapStatusRefusal(body),
            "pending" => new BillerStatusResult(BillerStatusKind.StillPending, null, null),
            _ => new BillerStatusResult(BillerStatusKind.Unavailable, null, null)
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
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private static T? Parse<T>(string body) where T : class
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(body, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string PhoneNumber(IReadOnlyDictionary<string, string> inputs) =>
        inputs.TryGetValue("phoneNumber", out var phone) && !string.IsNullOrWhiteSpace(phone)
            ? phone
            : throw new ArgumentException("phoneNumber is required for TopUpNet");

    private static BillerPaymentResult TimedOut() =>
        new(BillerPaymentStatus.TimedOut, null, null, null);

    private static BillerStatusResult MapStatusRefusal(StatusResponseDto body)
    {
        var raw = body.Reason ?? body.ErrorCode;
        var reason = raw is null ? BillerRefusalReason.BillerRejected : MapReason(raw);
        return new BillerStatusResult(BillerStatusKind.Refused, reason, raw);
    }

    private static BillerRefusalReason MapReason(string? code) => code switch
    {
        "TN-INVALID-PHONE" or "TN-404" => BillerRefusalReason.InvalidAccount,
        "TN-REJECTED" => BillerRefusalReason.BillerRejected,
        _ => BillerRefusalReason.Other
    };
}
