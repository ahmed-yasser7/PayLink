using System.Net.Http.Json;

namespace PayLink.MockBillers;

/// <summary>
/// TopUpNet (mobile top-up): asynchronous REST/JSON. Replies "ACCEPTED" first, then calls the
/// callback URL later with "success" or "failed" (see the CallbackOutcome and DuplicateCallback switches).
/// </summary>
public static class TopUpNetEndpoints
{
    private const string Biller = "topupnet";

    public sealed record TopUpRequest(string Reference, string PhoneNumber, decimal Amount, string CallbackUrl);

    public static void MapTopUpNet(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/topupnet");

        group.MapPost("/topups", async (
            TopUpRequest req,
            SwitchBoard board,
            MockStore store,
            IHttpClientFactory httpFactory,
            ILoggerFactory loggers,
            CancellationToken ct) =>
        {
            await board.LatencyAsync(Biller, ct);
            var sw = board.Get(Biller);
            if (sw.Mode == BillerMode.Down)
                return Results.StatusCode(503);

            var isNew = false;
            store.GetOrAddPayment(Biller, req.Reference, () =>
            {
                isNew = true;
                return new PaymentRecord(Biller, req.Reference, req.PhoneNumber, req.Amount, "pending", null, null, DateTimeOffset.UtcNow);
            });

            // A repeated request is answered again but does not schedule a second callback.
            if (isNew)
                _ = DeliverCallbackAsync(req, sw, store, httpFactory, loggers.CreateLogger("TopUpNet"));

            return Results.Accepted(value: new { reference = req.Reference, status = "ACCEPTED" });
        });

        group.MapGet("/topups/{reference}", async (
            string reference, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            await board.LatencyAsync(Biller, ct);
            if (board.Get(Biller).Mode == BillerMode.Down)
                return Results.StatusCode(503);

            var record = store.FindPayment(Biller, reference);
            if (record is null)
                return Results.NotFound(new { status = "NOT_FOUND", reference });

            var status = record.Status switch { "paid" => "success", "refused" => "failed", _ => "pending" };
            return Results.Ok(new { reference, status });
        });
    }

    private static async Task DeliverCallbackAsync(
        TopUpRequest req, BillerSwitch sw, MockStore store, IHttpClientFactory httpFactory, ILogger logger)
    {
        try
        {
            if (sw.CallbackOutcome == "never")
                return;

            await Task.Delay(sw.CallbackDelayMs);

            var success = sw.CallbackOutcome != "failed";
            var transactionId = success ? $"TN-{Guid.NewGuid():N}"[..12] : null;
            var code = success ? null : "TN-REJECTED";

            store.UpsertPayment(new PaymentRecord(
                Biller, req.Reference, req.PhoneNumber, req.Amount,
                success ? "paid" : "refused", transactionId, code, DateTimeOffset.UtcNow));

            var payload = new
            {
                reference = req.Reference,
                status = success ? "success" : "failed",
                transactionId,
                reason = code
            };

            var client = httpFactory.CreateClient();
            var sends = sw.DuplicateCallback ? 2 : 1;
            for (var i = 0; i < sends; i++)
            {
                var response = await client.PostAsJsonAsync(req.CallbackUrl, payload);
                logger.LogInformation("Callback {N} for {Reference} answered {Status}", i + 1, req.Reference, (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Callback for {Reference} could not be delivered", req.Reference);
        }
    }
}