using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PayLink.MockBillers;

/// <summary>ElectroCo API v2: new field names, piasters, every request signed (HMAC-SHA256). Shares the v1 store and switches.</summary>
public static class ElectroCoV2Endpoints
{
    private const string Biller = "electroco";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record TxnRequest(string IdempotencyKey, string MeterNo, long AmountPiasters);

    public static void MapElectroCoV2(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/electroco/v2");

        group.MapGet("/customers/{meter}/bill", async (
            string meter, HttpRequest http, IConfiguration cfg, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            if (!IsSigned(http, "", cfg)) return Unauthorized();
            await board.LatencyAsync(Biller, ct);
            if (board.Get(Biller).Mode == BillerMode.Down) return Results.StatusCode(503);

            return store.TryGetBill(Biller, meter, out var due)
                ? Results.Ok(new { meterNo = meter, amountPiasters = (long)(due * 100m), billId = $"EC2-{meter}" })
                : Results.NotFound(new { code = "E2-404" });
        });

        group.MapPost("/transactions", async (
            HttpRequest http, IConfiguration cfg, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            var body = await new StreamReader(http.Body, Encoding.UTF8).ReadToEndAsync(ct);
            if (!IsSigned(http, body, cfg)) return Unauthorized();

            TxnRequest? req;
            try { req = JsonSerializer.Deserialize<TxnRequest>(body, Json); }
            catch (JsonException) { req = null; }
            if (req is null || string.IsNullOrEmpty(req.IdempotencyKey)) return Results.BadRequest(new { code = "E2-400" });

            await board.LatencyAsync(Biller, ct);
            var sw = board.Get(Biller);
            if (sw.Mode == BillerMode.Down) return Results.StatusCode(503);
            if (sw.Mode == BillerMode.TimeoutNoRecord)
            {
                await Task.Delay(sw.TimeoutDelayMs, ct);
                return Results.StatusCode(504);
            }

            var record = store.GetOrAddPayment(Biller, req.IdempotencyKey, () => Decide(req, sw, store));
            if (sw.Mode == BillerMode.Timeout) await Task.Delay(sw.TimeoutDelayMs, ct);
            return Results.Ok(ToResponse(record));
        });

        group.MapGet("/transactions/{key}", async (
            string key, HttpRequest http, IConfiguration cfg, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            if (!IsSigned(http, "", cfg)) return Unauthorized();
            await board.LatencyAsync(Biller, ct);
            if (board.Get(Biller).Mode == BillerMode.Down) return Results.StatusCode(503);

            var record = store.FindPayment(Biller, key);
            return record is null
                ? Results.NotFound(new { state = "NOT_FOUND", idempotencyKey = key })
                : Results.Ok(ToResponse(record));
        });
    }

    private static IResult Unauthorized() => Results.Json(new { code = "E2-401" }, statusCode: 401);

    private static bool IsSigned(HttpRequest r, string body, IConfiguration cfg)
    {
        var secret = cfg["ElectroCo:V2SigningSecret"] ?? "";
        var ts = r.Headers["X-Timestamp"].ToString();
        var sig = r.Headers["X-Signature"].ToString().ToLowerInvariant();
        if (secret == "" || !long.TryParse(ts, out var t) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - t) > 300)
            return false;

        var data = Encoding.UTF8.GetBytes($"{r.Method.ToUpperInvariant()}\n{r.Path.ToUriComponent()}\n{ts}\n{body}");
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data)).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(sig));
    }

    private static PaymentRecord Decide(TxnRequest req, BillerSwitch sw, MockStore store)
    {
        var now = DateTimeOffset.UtcNow;
        var pounds = req.AmountPiasters / 100m;

        if (sw.Mode == BillerMode.Refuse)
            return new(Biller, req.IdempotencyKey, req.MeterNo, pounds, "refused", null, "E2-402", now);
        if (!store.TryGetBill(Biller, req.MeterNo, out _))
            return new(Biller, req.IdempotencyKey, req.MeterNo, pounds, "refused", null, "E2-404", now);

        return new(Biller, req.IdempotencyKey, req.MeterNo, pounds, "paid", $"EC2-TX-{Guid.NewGuid():N}"[..14], null, now);
    }

    private static object ToResponse(PaymentRecord r) => new
    {
        idempotencyKey = r.Reference,
        state = r.Status == "paid" ? "SETTLED" : "DECLINED",
        txnId = r.TransactionId,
        code = r.RefusalCode
    };
}