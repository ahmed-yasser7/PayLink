namespace PayLink.MockBillers;

/// <summary>ElectroCo (electricity), API v1: REST/JSON, fast, amounts in pounds, no signature.</summary>
public static class ElectroCoEndpoints
{
    private const string Biller = "electroco";

    public sealed record PaymentRequest(string Reference, string MeterNumber, decimal Amount);

    public static void MapElectroCo(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/electroco/v1");

        group.MapGet("/bills/{meter}", async (
            string meter, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            await board.LatencyAsync(Biller, ct);
            if (board.Get(Biller).Mode == BillerMode.Down)
                return Results.StatusCode(503);

            return store.TryGetBill(Biller, meter, out var due)
                ? Results.Ok(new { meterNumber = meter, amountDue = due, billRef = $"EC-{meter}" })
                : Results.NotFound(new { errorCode = "EC-404", message = "Meter not found" });
        });

        group.MapPost("/payments", async (
            PaymentRequest req, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            await board.LatencyAsync(Biller, ct);
            var sw = board.Get(Biller);
            if (sw.Mode == BillerMode.Down)
                return Results.StatusCode(503);

            if (sw.Mode == BillerMode.TimeoutNoRecord)
            {
                await Task.Delay(sw.TimeoutDelayMs, ct);
                return Results.StatusCode(504);
            }

            var record = store.GetOrAddPayment(Biller, req.Reference, () => Decide(req, sw, store));

            if (sw.Mode == BillerMode.Timeout)
                await Task.Delay(sw.TimeoutDelayMs, ct);

            return Results.Ok(ToResponse(record));
        });

        group.MapGet("/payments/{reference}", async (
            string reference, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            await board.LatencyAsync(Biller, ct);
            if (board.Get(Biller).Mode == BillerMode.Down)
                return Results.StatusCode(503);

            var record = store.FindPayment(Biller, reference);
            return record is null
                ? Results.NotFound(new { status = "NOT_FOUND", reference })
                : Results.Ok(ToResponse(record));
        });
    }

    private static PaymentRecord Decide(PaymentRequest req, BillerSwitch sw, MockStore store)
    {
        var now = DateTimeOffset.UtcNow;

        if (sw.Mode == BillerMode.Refuse)
            return new(Biller, req.Reference, req.MeterNumber, req.Amount, "refused", null, "EC-402", now);

        if (!store.TryGetBill(Biller, req.MeterNumber, out _))
            return new(Biller, req.Reference, req.MeterNumber, req.Amount, "refused", null, "EC-404", now);

        return new(Biller, req.Reference, req.MeterNumber, req.Amount, "paid", $"EC-TX-{Guid.NewGuid():N}"[..14], null, now);
    }

    private static object ToResponse(PaymentRecord r) => new
    {
        reference = r.Reference,
        status = r.Status == "paid" ? "PAID" : "REFUSED",
        transactionId = r.TransactionId,
        errorCode = r.RefusalCode
    };
}