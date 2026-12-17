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

    private Payment()
    {
        BillerCode = string.Empty;
        Reference = string.Empty;
        IdempotencyKey = string.Empty;
    }

    private Payment(
        Guid id,
        string reference,
        long customerUserId,
        string billerCode,
        string idempotencyKey,
        Money billAmount,
        Money fee)
    {
        Id = id;
        Reference = reference;
        CustomerUserId = customerUserId;
        BillerCode = billerCode;
        IdempotencyKey = idempotencyKey;
        BillAmount = billAmount;
        Fee = fee;
    }

    public Guid Id { get; private set; }
    public long CustomerUserId { get; private set; }
    public string BillerCode { get; private set; }
    public string Reference { get; private set; }
    public string IdempotencyKey { get; private set; }
    public Money BillAmount { get; private set; }
    public Money Fee { get; private set; }
    public Money Total => BillAmount + Fee;
    public PaymentStatus Status => _state.Status;

    // Used only by persistence: the current state as a string.
    private string PersistedStatus
    {
        get => _state.Status.ToString();
        set => _state = StateFor(Enum.Parse<PaymentStatus>(value));
    }

    /// <summary>One record per state change, starting with null -> Initiated. Refused or ignored events add nothing.</summary>
    public IReadOnlyList<PaymentStatusHistory> History => _history;

    /// <summary>Creates a payment in state Initiated.</summary>
    public static Payment Create(
        string reference,
        long customerUserId,
        string billerCode,
        string idempotencyKey,
        Money billAmount,
        Money fee,
        DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(customerUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(billerCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        var payment = new Payment(
            Guid.NewGuid(),
            reference,
            customerUserId,
            billerCode,
            idempotencyKey,
            billAmount,
            fee);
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

    private static IPaymentState StateFor(PaymentStatus status) => status switch
    {
        PaymentStatus.Initiated => new InitiatedState(),
        PaymentStatus.FundsHeld => new FundsHeldState(),
        PaymentStatus.SentToBiller => new SentToBillerState(),
        PaymentStatus.Unknown => new UnknownState(),
        PaymentStatus.Completed => new CompletedState(),
        PaymentStatus.Rejected => new RejectedState(),
        PaymentStatus.Failed => new FailedState(),
        PaymentStatus.Refunded => new RefundedState(),
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown payment status.")
    };
}