using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace PayLink.MockBillers;

/// <summary>
/// AquaCo (water): SOAP-style XML over one HTTP endpoint, slower, own field names and error codes.
/// Result codes: 0 ok, A-101 unknown customer, A-207 payment above the bill, A-300 refused, A-404 unknown transaction.
/// </summary>
public static class AquaCoEndpoints
{
    private const string Biller = "aquaco";
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";

    public static void MapAquaCo(this IEndpointRouteBuilder app)
    {
        app.MapPost("/aquaco/soap", async (
            HttpRequest http, SwitchBoard board, MockStore store, CancellationToken ct) =>
        {
            await board.LatencyAsync(Biller, ct);
            var sw = board.Get(Biller);
            if (sw.Mode == BillerMode.Down)
                return Results.StatusCode(503);

            XElement operation;
            try
            {
                using var reader = new StreamReader(http.Body, Encoding.UTF8);
                var doc = XDocument.Parse(await reader.ReadToEndAsync(ct));
                operation = doc.Descendants().First(e => e.Name.LocalName == "Body").Elements().First();
            }
            catch (Exception)
            {
                return Reply("Fault", new XElement("FaultString", "Malformed request"));
            }

            switch (operation.Name.LocalName)
            {
                case "GetBillRequest":
                    return GetBill(operation, store);
                case "PaymentStatusRequest":
                    return Status(operation, store);
                case "SubmitPaymentRequest":
                    return await SubmitAsync(operation, sw, store, ct);
                default:
                    return Reply("Fault", new XElement("FaultString", "Unknown operation"));
            }
        });
    }

    private static IResult GetBill(XElement op, MockStore store)
    {
        var customer = Value(op, "CustomerCode");
        return store.TryGetBill(Biller, customer, out var due)
            ? Reply("GetBillResponse",
                new XElement("ResultCode", "0"),
                new XElement("BillTotal", Format(due)),
                new XElement("BillRef", $"AQ-{customer}"))
            : Reply("GetBillResponse", new XElement("ResultCode", "A-101"), new XElement("ResultMessage", "Unknown customer"));
    }

    private static IResult Status(XElement op, MockStore store)
    {
        var record = store.FindPayment(Biller, Value(op, "TxnId"));
        if (record is null)
            return Reply("PaymentStatusResponse", new XElement("ResultCode", "A-404"));

        return Reply("PaymentStatusResponse",
            new XElement("ResultCode", "0"),
            new XElement("State", record.Status == "paid" ? "PAID" : "REFUSED"));
    }

    private static async Task<IResult> SubmitAsync(XElement op, BillerSwitch sw, MockStore store, CancellationToken ct)
    {
        var txn = Value(op, "TxnId");
        var customer = Value(op, "CustomerCode");
        var amount = decimal.Parse(Value(op, "PaymentAmount"), CultureInfo.InvariantCulture);

        if (sw.Mode == BillerMode.TimeoutNoRecord)
        {
            await Task.Delay(sw.TimeoutDelayMs, ct);
            return Results.StatusCode(504);
        }

        var record = store.GetOrAddPayment(Biller, txn, () => Decide(txn, customer, amount, sw, store));

        if (sw.Mode == BillerMode.Timeout)
            await Task.Delay(sw.TimeoutDelayMs, ct);

        return record.Status == "paid"
            ? Reply("SubmitPaymentResponse", new XElement("ResultCode", "0"), new XElement("ReceiptNo", record.TransactionId))
            : Reply("SubmitPaymentResponse", new XElement("ResultCode", record.RefusalCode));
    }

    private static PaymentRecord Decide(string txn, string customer, decimal amount, BillerSwitch sw, MockStore store)
    {
        var now = DateTimeOffset.UtcNow;

        if (sw.Mode == BillerMode.Refuse)
            return new(Biller, txn, customer, amount, "refused", null, "A-300", now);

        if (!store.TryGetBill(Biller, customer, out var due))
            return new(Biller, txn, customer, amount, "refused", null, "A-101", now);

        if (amount > due)
            return new(Biller, txn, customer, amount, "refused", null, "A-207", now);

        return new(Biller, txn, customer, amount, "paid", $"AQ-R-{Guid.NewGuid():N}"[..12], null, now);
    }

    private static string Value(XElement op, string name) =>
        op.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";

    private static string Format(decimal d) => d.ToString("F2", CultureInfo.InvariantCulture);

    private static IResult Reply(string name, params XElement[] content)
    {
        var doc = new XDocument(
            new XElement(Soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soap", Soap),
                new XElement(Soap + "Body", new XElement(name, content))));
        return Results.Content(doc.ToString(SaveOptions.DisableFormatting), "text/xml", Encoding.UTF8);
    }
}