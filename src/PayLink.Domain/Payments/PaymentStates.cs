namespace PayLink.Domain.Payments;

// The 8 states of brief section 2.5. Each class overrides only the events allowed from it.

public sealed class InitiatedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Initiated;

    // fraud checks pass AND the wallet has enough funds
    public override TransitionResult ApproveAndHoldFunds(Payment payment, DateTimeOffset at) =>
        Move(payment, new FundsHeldState());

    // a fraud check fails OR funds are insufficient (the caller passes the reason)
    public override TransitionResult Reject(Payment payment, string reason, DateTimeOffset at) =>
        Move(payment, new RejectedState());
}

public sealed class FundsHeldState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.FundsHeld;

    public override TransitionResult SendToBiller(Payment payment, DateTimeOffset at) =>
        Move(payment, new SentToBillerState());
}

public sealed class SentToBillerState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.SentToBiller;

    public override TransitionResult ApplyBillerSuccess(Payment payment, DateTimeOffset at) =>
        Move(payment, new CompletedState());

    public override TransitionResult ApplyBillerRefusal(Payment payment, string reason, DateTimeOffset at) =>
        Move(payment, new FailedState());

    // no answer within the biller timeout; the money stays held
    public override TransitionResult MarkUnknown(Payment payment, DateTimeOffset at) =>
        Move(payment, new UnknownState());
}

public sealed class UnknownState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Unknown;

    // later confirmed by a callback, a retry or the settlement file
    public override TransitionResult ApplyBillerSuccess(Payment payment, DateTimeOffset at) =>
        Move(payment, new CompletedState());

    // later refused, or reconciliation found no payment. Never refunded directly from here.
    public override TransitionResult ApplyBillerRefusal(Payment payment, string reason, DateTimeOffset at) =>
        Move(payment, new FailedState());
}

public sealed class FailedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Failed;

    // not final: the hold still has to be released to the wallet
    public override TransitionResult MarkRefunded(Payment payment, DateTimeOffset at) =>
        Move(payment, new RefundedState());
}

// Final states: they accept no event (the base class refuses everything).

public sealed class CompletedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Completed;
    protected override bool IsFinal => true;
}

public sealed class RejectedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Rejected;
    protected override bool IsFinal => true;
}

public sealed class RefundedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Refunded;
    protected override bool IsFinal => true;
}