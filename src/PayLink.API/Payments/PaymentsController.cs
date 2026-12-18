using Microsoft.AspNetCore.Mvc;

using PayLink.Application.Payments;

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

    [HttpPost("inquiries")]
    public Task<IActionResult> Inquire(InquiryRequestDto request, CancellationToken ct)
    {
        return Task.FromResult<IActionResult>(StatusCode(StatusCodes.Status501NotImplemented));
    }

    [HttpPost]
    public Task<IActionResult> Pay(
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        PayRequestDto request,
        CancellationToken ct)
    {
        return Task.FromResult<IActionResult>(StatusCode(StatusCodes.Status501NotImplemented));
    }

    [HttpGet("{reference}")]
    public Task<IActionResult> GetByReference(string reference, CancellationToken ct)
    {
        return Task.FromResult<IActionResult>(StatusCode(StatusCodes.Status501NotImplemented));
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