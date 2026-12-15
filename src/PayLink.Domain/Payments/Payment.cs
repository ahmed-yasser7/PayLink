using PayLink.Domain.Common;

namespace PayLink.Domain.Payments;

/// <summary>
/// The Payment aggregate. It holds its current state and forwards every event to it (State pattern).
/// Which transitions are allowed is decided by the state classes, exactly as in brief section 2.5.
/// Time is passed in ("at") so tests control the clock.
/// </summary>
public sealed class Payment
{
    private readonly List<PaymentStatusHistory> _history = new();
    private IPaymentState _state = new InitiatedState();

    private Payment(string reference, Money billAmount, Money fee)
    {
        Reference = reference;
        BillAmount = billAmount;
        Fee = fee;
    }

    public string Reference { get; }
    public Money BillAmount { get; }
    public Money Fee { get; }
    public Money Total => BillAmount + Fee;
    public PaymentStatus Status => _state.Status;

    /// <summary>One record per state change, starting with null -> Initiated. Refused or ignored events add nothing.</summary>
    public IReadOnlyList<PaymentStatusHistory> History => _history;

    /// <summary>Creates a payment in state Initiated.</summary>
    public static Payment Create(string reference, Money billAmount, Money fee, DateTimeOffset at)
    {
        var payment = new Payment(reference, billAmount, fee);
        payment._history.Add(new PaymentStatusHistory(null, PaymentStatus.Initiated, null, at));
        return payment;
    }

    /// <summary>Initiated -> FundsHeld: fraud checks passed and the wallet hold succeeded.</summary>
    public TransitionResult ApproveAndHoldFunds(DateTimeOffset at) => _state.ApproveAndHoldFunds(this, at);

    /// <summary>Initiated -> Rejected: a fraud check failed or funds were insufficient.</summary>
    public TransitionResult Reject(string reason, DateTimeOffset at) => _state.Reject(this, reason, at);

    /// <summary>FundsHeld -> SentToBiller: the request was sent to the biller.</summary>
    public TransitionResult SendToBiller(DateTimeOffset at) => _state.SendToBiller(this, at);

    /// <summary>SentToBiller or Unknown -> Completed: the biller confirmed.</summary>
    public TransitionResult ApplyBillerSuccess(DateTimeOffset at) => _state.ApplyBillerSuccess(this, at);

    /// <summary>SentToBiller or Unknown -> Failed: the biller refused, or reconciliation found no payment.</summary>
    public TransitionResult ApplyBillerRefusal(string reason, DateTimeOffset at) => _state.ApplyBillerRefusal(this, reason, at);

    /// <summary>SentToBiller -> Unknown: no answer within the timeout. Money stays held.</summary>
    public TransitionResult MarkUnknown(DateTimeOffset at) => _state.MarkUnknown(this, at);

    /// <summary>Failed -> Refunded: the hold was released to the wallet.</summary>
    public TransitionResult MarkRefunded(DateTimeOffset at) => _state.MarkRefunded(this, at);

    /// <summary>Called only by the state classes, after they decide a transition is allowed.</summary>
    internal void TransitionTo(IPaymentState next, string? reason, DateTimeOffset at)
    {
        _history.Add(new PaymentStatusHistory(_state.Status, next.Status, reason, at));
        _state = next;
    }
}