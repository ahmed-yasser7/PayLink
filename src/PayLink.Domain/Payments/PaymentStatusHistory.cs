namespace PayLink.Domain.Payments;

/// <summary>
/// One row of a payment's history: who moved from which state to which, when and why.
/// Maps to the payment_status_history table (ADR-003: owned by Payment Processing).
/// </summary>
/// <param name="From">Null for the first state (Initiated), like PaymentStateChanged.FromStatus.</param>
/// <param name="Reason">Customer-facing reason for Rejected/Failed; null otherwise.</param>
public sealed record PaymentStatusHistory(
    PaymentStatus? From,
    PaymentStatus To,
    string? Reason,
    DateTimeOffset OccurredAt);