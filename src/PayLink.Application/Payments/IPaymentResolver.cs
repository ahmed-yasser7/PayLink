namespace PayLink.Application.Payments;

/// <summary>
/// The ONLY way outside code can finish a payment that is waiting (Unknown, or Pending at the biller).
/// Owned by B (Payment module). Used by:
///   - Biller Integration: TopUpNet callbacks, Unknown retry results (A)
///   - Reconciliation: settlement file results (A)
/// Callers never change a payment directly (ADR-002). The Payment module applies the outcome through its
/// state machine, so only the transitions in section 2.5 can happen.
///
/// Must be idempotent: a duplicate callback, retry or redelivered message for an already final payment
/// returns AlreadyFinal, changes nothing, and is logged (hard case 6).
/// </summary>
public interface IPaymentResolver
{
    Task<ResolveResult> ResolveAsync(ResolvePaymentCommand command, CancellationToken ct = default);
}

public enum ResolutionOutcome
{
    BillerPaid,
    BillerFailed
}

public enum ResolutionSource
{
    Callback,
    StatusRetry,
    Reconciliation
}

/// <param name="ExternalEventId">Biller's callback/event id when it has one; stored for duplicate detection and audit.</param>
/// <param name="Reason">Customer-facing reason when the outcome is BillerFailed.</param>
public sealed record ResolvePaymentCommand(
    string PaymentReference,
    ResolutionOutcome Outcome,
    ResolutionSource Source,
    string? ExternalEventId,
    string? Reason);

public enum ResolveStatus
{
    Applied,            // state changed (Unknown/SentToBiller -> Completed or Failed)
    AlreadyFinal,       // payment already in a final state: ignored and logged
    PaymentNotFound,
    InvalidTransition   // state machine refused; logged for support
}

public sealed record ResolveResult(ResolveStatus Status);
