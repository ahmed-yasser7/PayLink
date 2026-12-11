using System.Globalization;
using System.Text;

namespace PayLink.MockBillers;

/// <summary>
/// Control panel for tests and the demo: flip failure switches, add bills, inspect what billers received,
/// and download the settlement CSV that Reconciliation will read.
/// </summary>
public static class AdminEndpoints
{
    public sealed record BillRequest(string Biller, string Account, decimal Amount);

    public sealed record InjectPayment(string Biller, string Reference, string Account, decimal Amount, string Status);

    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin");

        admin.MapGet("/switches", (SwitchBoard board) => Results.Ok(board.All()));

        admin.MapPut("/switches/{biller}", (string biller, SwitchUpdate update, SwitchBoard board) =>
            SwitchBoard.Billers.Contains(biller)
                ? Results.Ok(board.Update(biller, update))
                : Results.NotFound(new { error = $"Unknown biller '{biller}'" }));

        admin.MapPost("/reset", (SwitchBoard board, MockStore store) =>
        {
            board.Reset();
            store.Reset();
            return Results.NoContent();
        });

        admin.MapPost("/bills", (BillRequest req, MockStore store) =>
        {
            store.SetBill(req.Biller, req.Account, req.Amount);
            return Results.NoContent();
        });

        admin.MapGet("/payments", (string? biller, MockStore store) => Results.Ok(store.Payments(biller)));

        // Lets a test plant a payment the biller "received" (e.g. one PayLink holds as Failed).
        admin.MapPost("/payments", (InjectPayment req, MockStore store) =>
        {
            store.UpsertPayment(new PaymentRecord(
                req.Biller, req.Reference, req.Account, req.Amount, req.Status, $"INJ-{req.Reference}", null, DateTimeOffset.UtcNow));
            return Results.NoContent();
        });

        admin.MapGet("/settlement/{biller}", (string biller, DateOnly? date, MockStore store) =>
        {
            var day = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var csv = new StringBuilder("reference,account,amount,paidAt\n");
            foreach (var p in store.Payments(biller).Where(p => p.Status == "paid" && DateOnly.FromDateTime(p.At.UtcDateTime) == day))
            {
                csv.Append(p.Reference).Append(',')
                   .Append(p.Account).Append(',')
                   .Append(p.Amount.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                   .Append(p.At.ToString("O", CultureInfo.InvariantCulture)).Append('\n');
            }
            return Results.Text(csv.ToString(), "text/csv");
        });
    }
}