using PayLink.Application.Billers;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

/// <summary>
/// Orchestrates one bill payment (brief section 2.2): idempotency, fee, fraud checks, wallet hold,
/// biller call, and the result. Every state change goes through the Payment state machine, and the
/// payment is saved after each step, so a crash never loses where the money is.
/// </summary>
public sealed class PayBillService(
    IPaymentRepository payments,
    IServiceLookupPort services,
    IFeeCalculator fees,
    IFraudRule fraudChain,
    IWalletService wallets,
    IBillerAdapterFactory billers,
    IPaymentReferenceGenerator references,
    TimeProvider clock)
{
    private readonly IPaymentRepository _payments = payments;
    private readonly IServiceLookupPort _services = services;
    private readonly IFeeCalculator _fees = fees;
    private readonly IFraudRule _fraudChain = fraudChain;
    private readonly IWalletService _wallets = wallets;
    private readonly IBillerAdapterFactory _billers = billers;
    private readonly IPaymentReferenceGenerator _references = references;
    private readonly TimeProvider _clock = clock;

    public async Task<PayBillResult> PayAsync(PayBillCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. Idempotency (FR-10, hard case 1): a known key returns the stored result and charges nothing.
        var existing = await _payments.GetByIdempotencyKeyAsync(command.CustomerUserId, command.IdempotencyKey, ct);
        if (existing is not null)
        {
            return Replay(existing);
        }

        // 2. Find the biller BEFORE anything is created or held.
        var billerCode = await _services.GetBillerCodeAsync(command.ServiceId, ct)
            ?? throw new InvalidOperationException($"Service {command.ServiceId} does not exist.");
        var biller = _billers.GetAdapter(billerCode)
            ?? throw new InvalidOperationException($"No adapter is registered for biller '{billerCode}'.");

        // 3. Fee and total (total = bill + fee, inside Payment).
        var now = _clock.GetUtcNow();
        var fee = await _fees.CalculateFeeAsync(command.ServiceId, command.BillAmount, now, ct);

        // 4. Create the payment (Initiated) and save it. The unique index on (customer, key) catches
        //    a second identical request that arrived at the same moment.
        var payment = Payment.Create(
            _references.NewReference(),
            command.CustomerUserId,
            billerCode,
            command.IdempotencyKey,
            command.BillAmount,
            fee,
            now);
        await _payments.AddAsync(payment, ct);
        try
        {
            await _payments.SaveChangesAsync(ct);
        }
        catch (DuplicatePaymentException)
        {
            var winner = await _payments.GetByIdempotencyKeyAsync(command.CustomerUserId, command.IdempotencyKey, ct);
            if (winner is null)
            {
                throw;
            }

            return Replay(winner);
        }

        // 5. Fraud chain (Chain of Responsibility).
        var check = await _fraudChain.CheckAsync(
            new FraudContext(command.CustomerUserId, command.ServiceId, command.BillAmount, payment.Total, now), ct);
        if (!check.Passed)
        {
            throw new NotImplementedException("Rejected by a fraud rule: next red/green step (board task 6).");
        }

        // 6. Hold the total. The payment reference identifies the hold.
        var actorUserId = command.AgentUserId ?? command.CustomerUserId;
        var hold = await _wallets.HoldFundsAsync(
            new HoldRequest(command.WalletId, payment.Total, payment.Reference, actorUserId), ct);
        if (!hold.IsSuccess)
        {
            throw new NotImplementedException("Hold refused (insufficient funds): next red/green step (board task 6).");
        }

        payment.ApproveAndHoldFunds(now);
        await _payments.SaveChangesAsync(ct);

        // 7. Send to the biller. SentToBiller is saved first: if we crash during the call,
        //    the payment shows the biller may have it, so it is never refunded by mistake.
        payment.SendToBiller(now);
        await _payments.SaveChangesAsync(ct);

        var answer = await biller.PayAsync(
            new BillerPaymentRequest(
                payment.Reference,
                command.ServiceId,
                command.Inputs,
                command.BillAmount,
                command.InquiryReference),
            ct);

        // 8. Apply the biller's answer.
        switch (answer.Status)
        {
            case BillerPaymentStatus.Paid:
                await SettleAsync(command, payment, actorUserId, ct);
                payment.ApplyBillerSuccess(_clock.GetUtcNow());
                await _payments.SaveChangesAsync(ct);
                return Result(payment, CompletedMessage(payment), isReplay: false);

            case BillerPaymentStatus.TimedOut:
                // Hard case 2: Unknown, money stays held, never refunded automatically.
                payment.MarkUnknown(_clock.GetUtcNow());
                await _payments.SaveChangesAsync(ct);
                return Result(payment, ProcessingMessage(payment), isReplay: false);

            default:
                throw new NotImplementedException(
                    $"Biller answer {answer.Status}: next red/green step (board task 6).");
        }
    }

    /// <summary>Hold becomes a final charge; full fee to PayLink, 40% commission to the agent if any.</summary>
    private async Task SettleAsync(PayBillCommand command, Payment payment, long actorUserId, CancellationToken ct)
    {
        var commission = command.AgentWalletId is null
            ? Money.Zero
            : _fees.CalculateAgentCommission(payment.Fee);

        var settle = await _wallets.SettleHoldAsync(
            new SettleRequest(
                command.WalletId,
                payment.Reference,
                payment.Total,
                payment.Fee,
                command.AgentWalletId,
                commission,
                actorUserId),
            ct);

        if (!settle.IsSuccess)
        {
            // The biller has the money; a failed capture is a data error for support, not a customer outcome.
            throw new InvalidOperationException(
                $"Settling payment {payment.Reference} failed with {settle.Status}.");
        }
    }

    private static PayBillResult Replay(Payment payment) =>
        Result(payment, MessageFor(payment), isReplay: true);

    private static PayBillResult Result(Payment payment, string message, bool isReplay) =>
        new(payment.Reference, payment.Status, payment.BillAmount, payment.Fee, payment.Total, message, isReplay);

    /// <summary>The customer sentence for a payment's current status (used for replays).</summary>
    private static string MessageFor(Payment payment) => payment.Status switch
    {
        PaymentStatus.Completed => CompletedMessage(payment),
        PaymentStatus.Rejected or PaymentStatus.Failed or PaymentStatus.Refunded =>
            payment.History[^1].Reason ?? "Your payment could not be completed.",
        _ => ProcessingMessage(payment)
    };

    private static string CompletedMessage(Payment payment) =>
        $"Your payment of {payment.Total} was completed. Reference {payment.Reference}.";

    private static string ProcessingMessage(Payment payment) =>
        $"Your payment {payment.Reference} is being processed. We will notify you when the biller confirms it.";
}