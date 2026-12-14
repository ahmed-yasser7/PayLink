namespace PayLink.Domain.Payments;

/// <summary>
/// Outcome of asking a payment to change state. Business outcomes are returned, never thrown
/// (same rule as IPaymentResolver and IWalletService).
/// </summary>
public enum TransitionStatus
{
    Applied,            // the state changed
    InvalidTransition,  // the event is not allowed from the current state (brief section 2.5)
    AlreadyFinal        // the payment is already in a final state; nothing changed
}

public readonly record struct TransitionResult(TransitionStatus Status)
{
    public bool IsApplied => Status == TransitionStatus.Applied;
}