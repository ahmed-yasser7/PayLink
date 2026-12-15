using System.Globalization;
using System.Net;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using PayLink.Application.Billers;
using PayLink.Domain.Common;

namespace PayLink.Infrastructure.Billers.AquaCo;

public sealed class AquaCoAdapter(HttpClient http, TimeSpan timeout) : IBillerAdapter
{
    private const string Endpoint = "/aquaco/soap";
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XmlReaderSettings XmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null
    };

    // AquaCo SOAP/XML wire format: private to this folder, nothing outside sees it.
    private sealed record GetBillResponseDto(string? ResultCode, decimal? BillTotal, string? BillRef);
    private sealed record SubmitPaymentResponseDto(string? ResultCode, string? ReceiptNo);
    private sealed record PaymentStatusResponseDto(string? ResultCode, string? State);

    public async Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default)
    {
        var customer = CustomerCode(request.Inputs);
        var op = new XElement("GetBillRequest", new XElement("CustomerCode", customer));
        var res = await SendAsync(op, ct);

        if (res is not { Status: HttpStatusCode.OK })
        {
            return Inquiry(InquiryStatus.Unavailable);
        }

        var dto = ParseGetBill(res.Value.Body);
        if (dto is null)
        {
            return Inquiry(InquiryStatus.Unavailable);
        }

        if (dto.ResultCode == "A-101")
        {
            return Inquiry(InquiryStatus.BillNotFound);
        }

        if (dto.ResultCode != "0" || dto.BillTotal is null)
        {
            return Inquiry(InquiryStatus.Unavailable);
        }

        return dto.BillTotal.Value > 0m
            ? new InquiryResult(InquiryStatus.Found, Money.Egp(dto.BillTotal.Value), dto.BillRef)
            : Inquiry(InquiryStatus.NothingDue);
    }

    public async Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default)
    {
        var op = new XElement("SubmitPaymentRequest",
            new XElement("CustomerCode", CustomerCode(request.Inputs)),
            new XElement("PaymentAmount", request.BillAmount.Amount.ToString("F2", CultureInfo.InvariantCulture)),
            new XElement("TxnId", request.PaymentReference));

        var res = await SendAsync(op, ct);

        // Anything unclear after the request may have been sent => TimedOut (payment becomes Unknown).
        var dto = res is { Status: HttpStatusCode.OK } ? ParseSubmitPayment(res.Value.Body) : null;
        if (dto is null || string.IsNullOrWhiteSpace(dto.ResultCode))
        {
            return new BillerPaymentResult(BillerPaymentStatus.TimedOut, null, null, null);
        }

        return dto.ResultCode == "0"
            ? new BillerPaymentResult(BillerPaymentStatus.Paid, dto.ReceiptNo, null, null)
            : new BillerPaymentResult(BillerPaymentStatus.Refused, null, MapReason(dto.ResultCode), dto.ResultCode);
    }

    public async Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default)
    {
        var op = new XElement("PaymentStatusRequest", new XElement("TxnId", paymentReference));
        var res = await SendAsync(op, ct);

        var dto = res is { Status: HttpStatusCode.OK } ? ParsePaymentStatus(res.Value.Body) : null;
        if (dto is null)
        {
            return new BillerStatusResult(BillerStatusKind.Unavailable, null, null);
        }

        if (dto.ResultCode == "A-404")
        {
            return new BillerStatusResult(BillerStatusKind.NotFound, null, null);
        }

        if (dto.ResultCode != "0")
        {
            return new BillerStatusResult(BillerStatusKind.Unavailable, null, null);
        }

        return dto.State switch
        {
            "PAID" => new BillerStatusResult(BillerStatusKind.Paid, null, null),
            "REFUSED" => new BillerStatusResult(BillerStatusKind.Refused, BillerRefusalReason.BillerRejected, null),
            _ => new BillerStatusResult(BillerStatusKind.Unavailable, null, null)
        };
    }

    // Returns null on timeout or network error; rethrows only if the CALLER cancelled.
    private async Task<(HttpStatusCode Status, string Body)?> SendAsync(XElement operation, CancellationToken ct)
    {
        var envelope = new XDocument(
            new XElement(Soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soap", Soap),
                new XElement(Soap + "Body", operation)));

        using var content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var response = await http.PostAsync(Endpoint, content, cts.Token);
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

    private static XElement? ParseOperation(string body, string expectedName)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var sr = new StringReader(body);
            using var xr = XmlReader.Create(sr, XmlSettings);
            var doc = XDocument.Load(xr);
            var op = doc.Root?.Name.LocalName == "Envelope"
                ? doc.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Body")?.Elements().FirstOrDefault()
                : null;
            return op is not null && op.Name.LocalName == expectedName ? op : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static GetBillResponseDto? ParseGetBill(string body)
    {
        var op = ParseOperation(body, "GetBillResponse");
        if (op is null)
        {
            return null;
        }

        var resultCode = ElementValue(op, "ResultCode");
        var totalText = ElementValue(op, "BillTotal");
        decimal? total = decimal.TryParse(totalText, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

        return new GetBillResponseDto(resultCode, total, ElementValue(op, "BillRef"));
    }

    private static SubmitPaymentResponseDto? ParseSubmitPayment(string body)
    {
        var op = ParseOperation(body, "SubmitPaymentResponse");
        return op is null
            ? null
            : new SubmitPaymentResponseDto(ElementValue(op, "ResultCode"), ElementValue(op, "ReceiptNo"));
    }

    private static PaymentStatusResponseDto? ParsePaymentStatus(string body)
    {
        var op = ParseOperation(body, "PaymentStatusResponse");
        return op is null
            ? null
            : new PaymentStatusResponseDto(ElementValue(op, "ResultCode"), ElementValue(op, "State"));
    }

    private static string? ElementValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

    private static string CustomerCode(IReadOnlyDictionary<string, string> inputs) =>
        inputs.TryGetValue("customerCode", out var code) && !string.IsNullOrWhiteSpace(code)
            ? code
            : throw new ArgumentException("customerCode is required for AquaCo");

    private static InquiryResult Inquiry(InquiryStatus s) => new(s, Money.Egp(0m), null);

    private static BillerRefusalReason MapReason(string? code) => code switch
    {
        "A-101" => BillerRefusalReason.InvalidAccount,
        "A-207" => BillerRefusalReason.AmountExceedsBill,
        "A-300" => BillerRefusalReason.BillerRejected,
        _ => BillerRefusalReason.Other
    };
}