namespace PayLink.Domain.Payments;

/// <summary>
/// Default behaviour: every event is refused. A concrete state overrides ONLY the events brief section 2.5
/// allows from it, so "no other transitions" (FR-11) holds by construction: anything not overridden is refused.
/// </summary>
public abstract class PaymentStateBase : IPaymentState
{
    public abstract PaymentStatus Status { get; }

    public virtual TransitionResult ApproveAndHoldFunds(Payment payment, DateTimeOffset at) => Invalid();
    public virtual TransitionResult Reject(Payment payment, string reason, DateTimeOffset at) => Invalid();
    public virtual TransitionResult SendToBiller(Payment payment, DateTimeOffset at) => Invalid();
    public virtual TransitionResult ApplyBillerSuccess(Payment payment, DateTimeOffset at) => Invalid();
    public virtual TransitionResult ApplyBillerRefusal(Payment payment, string reason, DateTimeOffset at) => Invalid();
    public virtual TransitionResult MarkUnknown(Payment payment, DateTimeOffset at) => Invalid();
    public virtual TransitionResult MarkRefunded(Payment payment, DateTimeOffset at) => Invalid();

    /// <summary>Moves the payment to the next state and reports success.</summary>
    protected static TransitionResult Move(Payment payment, IPaymentState next)
    {
        payment.TransitionTo(next);
        return new TransitionResult(TransitionStatus.Applied);
    }

    private static TransitionResult Invalid() => new(TransitionStatus.InvalidTransition);
}