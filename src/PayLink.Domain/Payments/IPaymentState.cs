namespace PayLink.Domain.Payments;

/// <summary>
/// State pattern: one implementation per PaymentStatus. Each state decides which events it accepts
/// (brief section 2.5) and refuses the rest. The Payment aggregate only forwards events to its current state.
/// Lives in Domain, not Application: it is internal behaviour of the aggregate, not a port to the outside world.
/// </summary>
public interface IPaymentState
{
    PaymentStatus Status { get; }

    TransitionResult ApproveAndHoldFunds(Payment payment, DateTimeOffset at);
    TransitionResult Reject(Payment payment, string reason, DateTimeOffset at);
    TransitionResult SendToBiller(Payment payment, DateTimeOffset at);
    TransitionResult ApplyBillerSuccess(Payment payment, DateTimeOffset at);
    TransitionResult ApplyBillerRefusal(Payment payment, string reason, DateTimeOffset at);
    TransitionResult MarkUnknown(Payment payment, DateTimeOffset at);
    TransitionResult MarkRefunded(Payment payment, DateTimeOffset at);
}