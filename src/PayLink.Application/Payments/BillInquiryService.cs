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
    public async Task<BillInquiryResult?> InquireAsync(BillInquiryCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var billerCode = await _services.GetBillerCodeAsync(command.ServiceId, ct);
        if (billerCode is null)
        {
            return null;
        }

        var biller = _billers.GetAdapter(billerCode)
            ?? throw new InvalidOperationException($"No adapter is registered for biller '{billerCode}'.");

        var answer = await biller.InquireAsync(new InquiryRequest(command.ServiceId, command.Inputs), ct);
        if (answer.Status != InquiryStatus.Found)
        {
            // Nothing to pay: no fee is shown, so the customer is never quoted a total for nothing.
            return new BillInquiryResult(answer.Status, Money.Zero, Money.Zero, Money.Zero, null, NoBillMessage(answer.Status));
        }

        var fee = await _fees.CalculateFeeAsync(command.ServiceId, answer.BillAmount, _clock.GetUtcNow(), ct);
        var total = answer.BillAmount + fee;
        return new BillInquiryResult(
            InquiryStatus.Found,
            answer.BillAmount,
            fee,
            total,
            answer.BillerReference,
            $"Your bill is {answer.BillAmount}. PayLink's fee is {fee}, so you will pay {total}.");
    }

    private static string NoBillMessage(InquiryStatus status) => status switch
    {
        InquiryStatus.BillNotFound => "The bill was not found. Please check the details you entered.",
        InquiryStatus.NothingDue => "You have nothing to pay on this bill right now.",
        _ => "The biller is not answering right now. Please try again later."
    };
}