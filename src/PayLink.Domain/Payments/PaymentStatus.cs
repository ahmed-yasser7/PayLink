namespace PayLink.Domain.Payments;

/// <summary>
/// The eight payment states of the life cycle (brief section 2.5). Exactly one at any time.
/// Final states: Completed, Rejected, Refunded. Failed is not final (the hold must still be released).
/// Allowed transitions are enforced ONLY by the Payment module's state machine.
/// </summary>
public enum PaymentStatus
{
    Initiated,
    FundsHeld,
    SentToBiller,
    Unknown,
    Completed,
    Rejected,
    Failed,
    Refunded
}
