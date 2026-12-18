using Microsoft.AspNetCore.Mvc;

using PayLink.Application.Payments;
using PayLink.Domain.Common;

namespace PayLink.API.Payments;

/// <summary>
/// Payment Processing endpoints: bill inquiry (FR-8), pay a bill (FR-9, FR-10) and
/// search a payment by reference with its full history (FR-20).
/// </summary>
[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(
    PayBillService payBill,
    BillInquiryService inquiry,
    IPaymentRepository payments,
    IServiceLookupPort services) : ControllerBase
{
    public const string IdempotencyHeader = "Idempotency-Key";

    private readonly PayBillService _payBill = payBill;
    private readonly BillInquiryService _inquiry = inquiry;
    private readonly IPaymentRepository _payments = payments;
    private readonly IServiceLookupPort _services = services;

    /// <summary>FR-8: bill amount, fee and total before paying. Nothing is charged.</summary>
    [HttpPost("inquiries")]
    [ProducesResponseType<InquiryResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Inquire(InquiryRequestDto request, CancellationToken ct)
    {
        var result = await _inquiry.InquireAsync(new BillInquiryCommand(request.ServiceId, request.Inputs), ct);
        if (result is null)
        {
            return NotFound();
        }

        return Ok(new InquiryResponseDto(
            result.Status.ToString(),
            result.BillAmount.Amount,
            result.Fee.Amount,
            result.Total.Amount,
            result.InquiryReference,
            result.CustomerMessage));
    }

    /// <summary>
    /// FR-9: pay a bill from the wallet. The Idempotency-Key header is required (FR-10, hard case 1):
    /// a new payment answers 201, a repeated key answers 200 with the original result and charges nothing.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<PayResponseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<PayResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Pay(
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        PayRequestDto request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return BadRequest($"The {IdempotencyHeader} header is required.");
        }

        // Checked here so an unknown service is a 404 and nothing is created or held.
        if (await _services.GetBillerCodeAsync(request.ServiceId, ct) is null)
        {
            return NotFound();
        }

        var result = await _payBill.PayAsync(
            new PayBillCommand(
                request.CustomerUserId,
                request.WalletId,
                request.ServiceId,
                request.Inputs,
                Money.Egp(request.BillAmount),
                idempotencyKey,
                request.InquiryReference,
                request.AgentUserId,
                request.AgentWalletId),
            ct);

        var body = new PayResponseDto(
            result.Reference,
            result.Status.ToString(),
            result.BillAmount.Amount,
            result.Fee.Amount,
            result.Total.Amount,
            result.CustomerMessage,
            result.IsReplay);

        return result.IsReplay
            ? Ok(body)
            : CreatedAtAction(nameof(GetByReference), new { reference = result.Reference }, body);
    }

    /// <summary>FR-20: support searches a payment by reference and sees its full history.</summary>
    [HttpGet("{reference}")]
    [ProducesResponseType<PaymentDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByReference(string reference, CancellationToken ct)
    {
        var payment = await _payments.GetByReferenceAsync(reference, ct);
        if (payment is null)
        {
            return NotFound();
        }

        return Ok(new PaymentDetailsDto(
            payment.Reference,
            payment.Status.ToString(),
            payment.CustomerUserId,
            payment.BillerCode,
            payment.BillAmount.Amount,
            payment.Fee.Amount,
            payment.Total.Amount,
            payment.History
                .Select(h => new PaymentHistoryDto(h.From?.ToString(), h.To.ToString(), h.Reason, h.OccurredAt))
                .ToList()));
    }
}

public sealed record InquiryRequestDto(long ServiceId, Dictionary<string, string> Inputs);

public sealed record InquiryResponseDto(
    string Status, decimal BillAmount, decimal Fee, decimal Total, string? InquiryReference, string Message);

/// <param name="CustomerUserId">Who pays. Taken from the body because the API has no login yet (known gap).</param>
public sealed record PayRequestDto(
    long CustomerUserId,
    long WalletId,
    long ServiceId,
    Dictionary<string, string> Inputs,
    decimal BillAmount,
    string? InquiryReference = null,
    long? AgentUserId = null,
    long? AgentWalletId = null);

public sealed record PayResponseDto(
    string Reference, string Status, decimal BillAmount, decimal Fee, decimal Total, string Message, bool IsReplay);

public sealed record PaymentHistoryDto(string? From, string To, string? Reason, DateTimeOffset At);

public sealed record PaymentDetailsDto(
    string Reference,
    string Status,
    long CustomerUserId,
    string BillerCode,
    decimal BillAmount,
    decimal Fee,
    decimal Total,
    IReadOnlyList<PaymentHistoryDto> History);