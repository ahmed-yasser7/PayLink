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
    IWalletRepository walletRecords,
    IBillerAdapterFactory billers,
    IPaymentReferenceGenerator references,
    TimeProvider clock)
{
    private readonly IPaymentRepository _payments = payments;
    private readonly IServiceLookupPort _services = services;
    private readonly IFeeCalculator _fees = fees;
    private readonly IFraudRule _fraudChain = fraudChain;
    private readonly IWalletService _wallets = wallets;

    // Read only: used to check who owns the paying wallet. Money moves only through IWalletService (ADR-002).
    private readonly IWalletRepository _walletRecords = walletRecords;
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

        // 4b. The paying wallet must belong to the customer (an agent is only the actor, FR-17).
        //     Checked before the fraud chain so someone else's wallet id cannot trip this customer's limits.
        var wallet = await _walletRecords.GetAsync(command.WalletId);
        if (wallet is null)
        {
            return await RejectAsync(payment, HoldMessage(WalletOperationStatus.WalletNotFound), ct);
        }

        if (wallet.OwnerAccountId != command.CustomerUserId)
        {
            return await RejectAsync(
                payment, "Your payment was rejected because this wallet does not belong to you.", ct);
        }

        // 5. Fraud chain (Chain of Responsibility).
        var check = await _fraudChain.CheckAsync(
            new FraudContext(command.CustomerUserId, command.ServiceId, command.BillAmount, payment.Total, now), ct);
        if (!check.Passed)
        {
            // Initiated -> Rejected. Nothing was held. The support detail stays in the fraud result, not the message.
            return await RejectAsync(payment, FraudMessage(check.Reason), ct);
        }

        // 6. Hold the total. The payment reference identifies the hold.
        var actorUserId = command.AgentUserId ?? command.CustomerUserId;
        var hold = await _wallets.HoldFundsAsync(
            new HoldRequest(command.WalletId, payment.Total, payment.Reference, actorUserId), ct);
        if (!hold.IsSuccess)
        {
            // Hard case 4: the wallet refused the hold, so the balance never goes negative.
            return await RejectAsync(payment, HoldMessage(hold.Status), ct);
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

            case BillerPaymentStatus.Refused:
                return await RefuseAndRefundAsync(command, payment, actorUserId, RefusalMessage(answer.Reason), ct);

            case BillerPaymentStatus.Pending:
                // TopUpNet: accepted, the final answer arrives by callback through IPaymentResolver.
                // The payment stays SentToBiller and the money stays held.
                return Result(payment, ProcessingMessage(payment), isReplay: false);

            default:
                throw new InvalidOperationException($"Unexpected biller answer {answer.Status}.");
        }
    }

    /// <summary>Initiated -> Rejected, saved, with the customer sentence as the history reason.</summary>
    private async Task<PayBillResult> RejectAsync(Payment payment, string message, CancellationToken ct)
    {
        payment.Reject(message, _clock.GetUtcNow());
        await _payments.SaveChangesAsync(ct);
        return Result(payment, message, isReplay: false);
    }

    /// <summary>
    /// Hard case 3: SentToBiller -> Failed, release the hold, then Failed -> Refunded.
    /// Refunded is recorded ONLY after the wallet confirms the release; otherwise the payment stays Failed
    /// (not final) so support or a retry can release it later.
    /// </summary>
    private async Task<PayBillResult> RefuseAndRefundAsync(
        PayBillCommand command, Payment payment, long actorUserId, string message, CancellationToken ct)
    {
        payment.ApplyBillerRefusal(message, _clock.GetUtcNow());
        await _payments.SaveChangesAsync(ct);

        var release = await _wallets.ReleaseHoldAsync(
            new ReleaseRequest(command.WalletId, payment.Reference, message, actorUserId), ct);
        if (release.IsSuccess)
        {
            payment.MarkRefunded(_clock.GetUtcNow());
            await _payments.SaveChangesAsync(ct);
        }

        return Result(payment, message, isReplay: false);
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
        PaymentStatus.Rejected or PaymentStatus.Failed or PaymentStatus.Refunded => FailureReason(payment),
        _ => ProcessingMessage(payment)
    };

    /// <summary>The sentence stored when the payment was Rejected or Failed (Refunded itself carries no reason).</summary>
    private static string FailureReason(Payment payment) =>
        payment.History
            .LastOrDefault(h => h.To is PaymentStatus.Rejected or PaymentStatus.Failed)?.Reason
        ?? "Your payment could not be completed.";

    private static string FraudMessage(RejectionReason? reason) => reason switch
    {
        RejectionReason.AccountBlocked =>
            "Your payment was rejected because your account is blocked. Please contact support.",
        RejectionReason.ServiceInactive =>
            "Your payment was rejected because this service is not available right now.",
        RejectionReason.DailyLimitExceeded =>
            "Your payment was rejected because it would exceed your daily limit.",
        RejectionReason.VelocityExceeded =>
            "Your payment was rejected because you made too many payments in a short time. Please try again in a few minutes.",
        RejectionReason.BelowMinimumAmount =>
            "Your payment was rejected because the amount is below the minimum allowed.",
        RejectionReason.AboveMaximumAmount =>
            "Your payment was rejected because the amount is above the maximum allowed.",
        _ => "Your payment was rejected."
    };

    private static string HoldMessage(WalletOperationStatus status) => status switch
    {
        WalletOperationStatus.InsufficientFunds =>
            "Your payment was rejected because of insufficient balance in your wallet.",
        WalletOperationStatus.WalletNotFound =>
            "Your payment was rejected because your wallet was not found.",
        _ => "Your payment was rejected because your wallet could not reserve the amount."
    };

    private static string RefusalMessage(BillerRefusalReason? reason) => reason switch
    {
        BillerRefusalReason.AmountExceedsBill =>
            "The biller refused the payment because the amount is more than the bill.",
        BillerRefusalReason.InvalidAccount =>
            "The biller refused the payment because the account number is not valid.",
        BillerRefusalReason.BillAlreadyPaid =>
            "The biller refused the payment because the bill is already paid.",
        _ => "The biller refused the payment."
    };

    private static string CompletedMessage(Payment payment) =>
        $"Your payment of {payment.Total} was completed. Reference {payment.Reference}.";

    private static string ProcessingMessage(Payment payment) =>
        $"Your payment {payment.Reference} is being processed. We will notify you when the biller confirms it.";
}