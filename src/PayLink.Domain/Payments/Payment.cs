using PayLink.Domain.Common;

namespace PayLink.Domain.Payments;

/// <summary>
/// The Payment aggregate. Allowed transitions are exactly the ones in brief section 2.5.
///
/// *** RED STUB *** Every member throws NotImplementedException so the project compiles and
/// the transition tests fail for the right reason. The real State-pattern code replaces this
/// in the green commit. Time is passed in ("at") so tests control the clock.
/// </summary>
public sealed class Payment
{
    private Payment() { }

    public string Reference => throw new NotImplementedException();
    public PaymentStatus Status => throw new NotImplementedException();
    public IReadOnlyList<PaymentStatusHistory> History => throw new NotImplementedException();

    /// <summary>Creates a payment in state Initiated.</summary>
    public static Payment Create(string reference, Money billAmount, Money fee, DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>Initiated -> FundsHeld: fraud checks passed and the wallet hold succeeded.</summary>
    public TransitionResult ApproveAndHoldFunds(DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>Initiated -> Rejected: a fraud check failed or funds were insufficient.</summary>
    public TransitionResult Reject(string reason, DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>FundsHeld -> SentToBiller: the request was sent to the biller.</summary>
    public TransitionResult SendToBiller(DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>SentToBiller or Unknown -> Completed: the biller confirmed (live answer, callback, retry or settlement file).</summary>
    public TransitionResult ApplyBillerSuccess(DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>SentToBiller or Unknown -> Failed: the biller refused, or reconciliation found no payment.</summary>
    public TransitionResult ApplyBillerRefusal(string reason, DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>SentToBiller -> Unknown: no answer within the timeout. Money stays held.</summary>
    public TransitionResult MarkUnknown(DateTimeOffset at)
        => throw new NotImplementedException();

    /// <summary>Failed -> Refunded: the hold was released to the wallet.</summary>
    public TransitionResult MarkRefunded(DateTimeOffset at)
        => throw new NotImplementedException();
}