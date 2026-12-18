using PayLink.Application.Billers;
using PayLink.Application.Fees;
using PayLink.Domain.Common;

namespace PayLink.Application.Payments;

/// <summary>A customer asks what a bill costs before paying (FR-8, brief 2.2 steps 2 and 3).</summary>
/// <param name="Inputs">The fields the service needs, for example "meterNumber".</param>
public sealed record BillInquiryCommand(long ServiceId, IReadOnlyDictionary<string, string> Inputs);

/// <summary>What the customer sees before paying: bill, PayLink fee and total. Nothing is charged.</summary>
/// <param name="InquiryReference">The biller's bill reference, passed back in the pay request.</param>
public sealed record BillInquiryResult(
    InquiryStatus Status,
    Money BillAmount,
    Money Fee,
    Money Total,
    string? InquiryReference,
    string CustomerMessage);

/// <summary>Bill inquiry: asks the biller what is owed and adds PayLink's fee.</summary>
public sealed class BillInquiryService(
    IServiceLookupPort services,
    IBillerAdapterFactory billers,
    IFeeCalculator fees,
    TimeProvider clock)
{
    private readonly IServiceLookupPort _services = services;
    private readonly IBillerAdapterFactory _billers = billers;
    private readonly IFeeCalculator _fees = fees;
    private readonly TimeProvider _clock = clock;

    /// <summary>Null when the service does not exist.</summary>
    public Task<BillInquiryResult?> InquireAsync(BillInquiryCommand command, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }
}